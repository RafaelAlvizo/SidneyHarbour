using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    public static partial class SidneyHousing
    {
        // =====================================================================================================
        // two-lot houses (House 2): neighbouring lots that take one together, and the lots whose house moved
        // =====================================================================================================
        /// <summary>House 2 on the saved scene (the Town Planner proposal town-plan, Oakville Avenue corner): the named kit on
        /// its two storybook lots with the planner's removals (SidneyRebuild.InstallNamedKits), then the house types with
        /// the lots re-plotted, paired and given House 2's rooms (InstallHouseTypes).  Then PlayerOnly.</summary>
        [MenuItem("Sidney Harbor/Install House 2 (saved scene)")]
        public static void InstallHouse2()
        {
            SidneyRebuild.InstallNamedKits();
            InstallHouseTypes();
        }

        /// <summary>Pair every lot with the neighbouring lot a two-lot house (SidHouseType.lots 2) can take with it: the next
        /// lot along the same street side (same facing, fronts within 1 m, side yards up to 8 m apart) where the house, its
        /// front path and its driveway pass the same scene checks as one lot does (CheckPair).  A lot keeps one partner, the
        /// nearest; the pair's yard pieces that make way are listed (pairYard).  A lot that is wide enough on its own (two old
        /// lots made into one) needs no partner.  Then House 2's rooms go under every lot that offers it.</summary>
        static void TwoLotHouses(List<SidHousePlot> plots, List<SidHouseType> types, Surroundings world, Plan twoPlan)
        {
            var two = types.Where(t => t.lots > 1).ToList();
            int paired = 0, frames = 0;
            foreach (var p in plots) { p.partner = ""; p.pairCenter = p.pairSize = Vector2.zero; p.pairYard = new List<GameObject>(); }
            foreach (var a in plots)
            {
                foreach (var t in two) if (!a.Fits(t)) a.types.Remove(t.id);
                // a lot wide enough on its own (two old lots made one): the old divider between them must be gone too
                foreach (var t in two.Where(t => a.types.Contains(t.id)))
                {
                    int dividers = Dividers(HouseBox(a, t, a.groundY, 0.05f)) + Dividers(DriveBox(a, t, a.groundY));
                    Report.Add("  " + a.id + " takes " + t.id + " on its own" + (dividers == 0 ? "; no old garden divider where it stands" : "; WARNING " + dividers + " triangles of an old garden divider where it stands (" + string.Join(", ", DividerMeshes) + ")"));
                    if (dividers > 0 && a.existingHouse) DividerExtent(ResidentialPlot(a.existingHouse));
                }
                if (!a.room || !a.frame || two.Count == 0 || two.All(t => a.Fits(t))) continue;
                SidHousePlot bestPlot = null, bestSite = null; float bestGap = float.MaxValue; List<GameObject> bestSoft = null;
                List<(Vector3 c, Vector3 half, Quaternion q)> bestDividers = null;
                foreach (var b in plots)
                {
                    // (a lot that already takes a two-lot house on its own ground is no one's partner)
                    if (b == a || !b.room || Mathf.Abs(Mathf.DeltaAngle(a.yaw, b.yaw)) > 1f || two.Any(t => b.Fits(t))) continue;
                    var l = a.Local(new Vector3(b.center.x, 0, b.center.y));
                    float gap = Mathf.Abs(l.x) - (a.size.x + b.size.x) / 2;
                    if (gap < -0.3f || gap > 8f || Mathf.Abs(a.size.y / 2 - (l.y + b.size.y / 2)) > 1f) continue;
                    // both lots together: across both, and from the back of the deeper one to the front of the one nearer the street
                    float x0 = Mathf.Min(-a.size.x / 2, l.x - b.size.x / 2), x1 = Mathf.Max(a.size.x / 2, l.x + b.size.x / 2);
                    float z0 = Mathf.Min(-a.size.y / 2, l.y - b.size.y / 2), z1 = Mathf.Max(a.size.y / 2, l.y + b.size.y / 2);
                    var c = a.World((x0 + x1) / 2, (z0 + z1) / 2);
                    var site = new SidHousePlot { id = a.id, label = a.label, center = new Vector2(c.x, c.z), size = new Vector2(x1 - x0, z1 - z0), yaw = a.yaw, groundY = a.groundY };
                    foreach (var t in two)
                    {
                        if (!site.Fits(t)) { Report.Add("  " + a.id + " + " + b.id + ": " + t.id + " does not fit the two lots (" + site.size.x.ToString("F1") + " x " + site.size.y.ToString("F1") + " m)"); continue; }
                        var why = CheckPair(site, t, a, b, plots, world, out var soft, out var dividerBoxes);
                        if (why != null) { Report.Add("  " + a.id + " + " + b.id + ": " + t.id + " not offered (" + why + ")"); continue; }
                        if (gap < bestGap - 0.01f || Mathf.Abs(gap - bestGap) <= 0.01f && string.CompareOrdinal(b.id, bestPlot.id) < 0)
                        { bestPlot = b; bestSite = site; bestGap = gap; bestSoft = soft; bestDividers = dividerBoxes; }
                    }
                }
                if (bestPlot == null) continue;
                a.partner = bestPlot.id; a.pairCenter = bestSite.center; a.pairSize = bestSite.size;
                a.pairYard = bestSoft.Distinct().Where(g => !a.existingYard.Contains(g) && !a.buildOnlyYard.Contains(g) && !bestPlot.existingYard.Contains(g) && !bestPlot.buildOnlyYard.Contains(g)).ToList();
                // the old garden fence between the two lots (or across the driveway) goes only while House 2 stands there: it is
                // taken out of the merged mesh into an object of its own, which the pair's yard hides (approved 2026-11-10)
                a.pairYard.AddRange(PairDividers(a, bestPlot, bestDividers));
                foreach (var t in two) if (!a.types.Contains(t.id) && bestSite.Fits(t)) a.types.Add(t.id);
                paired++;
                Report.Add("  " + a.id + " pairs with " + bestPlot.id + " for " + string.Join("/", two.Select(t => t.id)) + " (" + bestSite.size.x.ToString("F1") + " x " + bestSite.size.y.ToString("F1")
                    + " m" + (a.pairYard.Count > 0 ? "; " + string.Join(", ", a.pairYard.Select(g => g.name)) + " make way" : "") + ")");
            }
            // House 2's rooms under every lot that offers it (and none under the others: the scene stays smaller)
            foreach (var p in plots)
            {
                var roomT = p.room ? p.room.transform : null; if (!roomT) continue;
                var old = roomT.Find(Plans[HouseTwo.Kind]);
                if (old) { p.interiors.RemoveAll(i => i == null || i.frame == old || !i.frame); Object.DestroyImmediate(old.gameObject); }
                if (!two.Any(t => p.types.Contains(t.id) && t.interior == HouseTwo.Kind)) continue;
                p.interiors.Add(BuildFrame(roomT, p, twoPlan, false)); frames++;
            }
            Report.Add("two-lot houses: " + paired + " lots paired with a neighbour, " + plots.Count(p => two.Any(t => p.types.Contains(t.id))) + " lots offer " + string.Join("/", two.Select(t => t.id))
                + ", " + frames + " House 2 interiors built");
        }

        /// <summary>The two lots together take house t: no third lot inside them, ground and slope, no road, nothing that must
        /// stay reachable, nothing solid where the house, its front path or its driveway would stand (yard pieces may make
        /// way: soft), no neighbour's eaves, and no garden divider of the old town between the lots (it is part of the merged
        /// ground meshes and can't stand inside a house).  The two lots' own houses don't count: they go while it stands.
        /// Null when it passes, else why not.</summary>
        static string CheckPair(SidHousePlot site, SidHouseType t, SidHousePlot a, SidHousePlot b, List<SidHousePlot> plots, Surroundings world, out List<GameObject> soft,
            out List<(Vector3 c, Vector3 half, Quaternion q)> dividerBoxes)
        {
            soft = new List<GameObject>(); dividerBoxes = new List<(Vector3, Vector3, Quaternion)>();
            var sb = PlotBounds(site);
            foreach (var o in plots) if (o != a && o != b && PlotBounds(o).Overlaps(sb)) return "it would run into " + o.id;
            var hs = new List<float>();
            for (int i = 0; i <= 6; i++)
                for (int j = 0; j <= 6; j++)
                {
                    var p = site.World((i / 6f - 0.5f) * site.size.x, (j / 6f - 0.5f) * site.size.y);
                    float g = Ground(p, out bool found);
                    if (!found) return "no ground at " + p.ToString("F1");
                    hs.Add(g);
                }
            hs.Sort(); site.groundY = hs[hs.Count / 2];
            if (hs[hs.Count - 1] - hs[0] > 0.45f) return "the lawn rises " + (hs[hs.Count - 1] - hs[0]).ToString("F2") + " m";
            if (SidneySurface.Load())
                for (float x = -site.size.x / 2; x <= site.size.x / 2 + 0.01f; x += 0.5f)
                    for (float z = -site.size.y / 2; z <= site.size.y / 2 + 0.01f; z += 0.5f)
                        if (SidneySurface.IsRoad(site.World(x, z))) return "road at " + site.World(x, z).ToString("F1");
            foreach (var (p, what) in world.points) if (site.Contains(p, 1.2f)) return what + " is on the lots";
            bool Theirs(Transform tr) => a.existingHouse && tr.IsChildOf(a.existingHouse.transform) || b.existingHouse && tr.IsChildOf(b.existingHouse.transform);
            foreach (var (c, half, q) in new[] { HouseBox(site, t, site.groundY, 0.1f), PathBox(site, t, site.groundY), DriveBox(site, t, site.groundY) })
                foreach (var col in Physics.OverlapBox(c, half, q, ~(1 << 4), QueryTriggerInteraction.Ignore))
                {
                    if (IsGround(col) || col is CharacterController || col.GetComponentInParent<SidNPC>() || col.GetComponentInParent<SidWalker>() || col.GetComponentInParent<SidExtra>()
                        || col.GetComponentInParent<SidVehicle>() && !col.GetComponentInParent<SidVehicle>().playerCar || Theirs(col.transform)
                        || col.name.StartsWith(PairDividerName, System.StringComparison.Ordinal)) continue;      // (an old fence already made to give way)
                    var s = SoftProp(col.gameObject, site);
                    if (s) { soft.Add(s); continue; }
                    return "blocked by " + col.name + (col.transform.parent ? " (" + col.transform.parent.name + ")" : "");
                }
            var hb = HouseBox(site, t, site.groundY, 0f);
            var mine = new Bounds(hb.c, Vector3.zero);
            foreach (var sx in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f }) mine.Encapsulate(hb.c + hb.q * new Vector3(sx * hb.half.x, 0, sz * hb.half.z));
            mine.size = new Vector3(mine.size.x, 10, mine.size.z);
            foreach (var (bb, name, building) in world.buildings)
            {
                if (Theirs(building)) continue;
                float ox = Mathf.Min(mine.max.x, bb.max.x) - Mathf.Max(mine.min.x, bb.min.x), oz = Mathf.Min(mine.max.z, bb.max.z) - Mathf.Max(mine.min.z, bb.min.z);
                if (ox > 0.05f && oz > 0.05f) return "the roof would touch " + name;
            }
            // an old garden fence where the house or its driveway would stand is not a reason: it makes way while House 2 stands
            foreach (var box in new[] { HouseBox(site, t, site.groundY, 0.05f), DriveBox(site, t, site.groundY) })
                if (Dividers(box) > 0) dividerBoxes.Add(box);
            return null;
        }

        /// <summary>The driveway of a house with a garage, from the garage door to the lot's front edge (for the checks).</summary>
        static (Vector3 c, Vector3 half, Quaternion q) DriveBox(SidHousePlot plot, SidHouseType t, float y)
        {
            if (!t.HasDrive) return (plot.World(0, 0, y - 100f), Vector3.one * 0.01f, plot.Rotation);
            float z0 = plot.FrontZ(t) + t.drive.z + 0.05f, z1 = plot.size.y / 2 + 0.2f;
            float x0 = -t.BodyCentreX + t.drive.x, x1 = -t.BodyCentreX + t.drive.y;
            return (plot.World((x0 + x1) / 2, (z0 + z1) / 2, y + 1.1f), new Vector3((x1 - x0) / 2, 0.95f, Mathf.Max(0.1f, (z1 - z0) / 2)), plot.Rotation);
        }

        /// <summary>sidney_plots.json "approvedBoundaryCuts" on the saved scene (the full Install cuts them in the original
        /// meshes, CutApprovedDividers): each entry is cut out of the mesh as it is now, even one already corrected for
        /// another lot.  Idempotent: an entry that finds nothing left to cut changes nothing.  The entry is written in its
        /// lot's own frame (the data plot, or the frame ResidentialPlot makes from the lot's house).</summary>
        static void ApplyApprovedCuts(Dictionary<string, object> data, SidHousing housing)
        {
            var town = GameObject.Find("Sidney (town)"); if (!town) return;
            // only the lots made again from a moved house (renamedPlots): the others' cuts are the full Install's business
            foreach (var entry in (data.L("approvedBoundaryCuts") ?? new List<object>()).OfType<Dictionary<string, object>>().Where(e => housing.renamed.Any(r => r.to == e.S("plot"))))
            {
                string id = entry.S("plot");
                var pd = data.L("plots").OfType<Dictionary<string, object>>().FirstOrDefault(p => p.S("id") == id);
                var lot = housing.plots.FirstOrDefault(p => p.id == id);
                var frame = pd != null ? new SidHousePlot { id = id, center = SidneyJson.ToV2(pd.L("center")), size = SidneyJson.ToV2(pd.L("size")), yaw = pd.F("yaw") }
                    : lot != null && lot.existingHouse ? ResidentialPlot(lot.existingHouse) : null;
                if (frame == null) { Report.Add("  approved divider " + id + ": no such lot (skipped)"); continue; }
                string meshName = entry.S("mesh"), material = entry.S("material");
                var mf = town.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name == meshName);
                var mr = mf ? mf.GetComponent<MeshRenderer>() : null;
                if (!mf || !mr || !mf.sharedMesh || !mf.sharedMesh.isReadable) { Report.Add("  approved divider " + id + ": mesh " + meshName + " not found (skipped)"); continue; }
                var lower = SidneyJson.ToV2(entry.L("min")); var upper = SidneyJson.ToV2(entry.L("max"));
                var cut = new GateBox { origin = new Vector3(frame.center.x, 0, frame.center.y), rot = frame.Rotation,
                    min = new Vector3(lower.x, entry.F("minY"), lower.y), max = new Vector3(upper.x, entry.F("maxY"), upper.y) };
                var src = mf.sharedMesh; var mats = mr.sharedMaterials;
                // already cut (a second run): nothing of the divider's material is left inside the box
                bool any = false; var inv = Quaternion.Inverse(frame.Rotation); var l2w = mf.transform.localToWorldMatrix; var verts = src.vertices;
                for (int s = 0; s < src.subMeshCount && !any; s++)
                {
                    if (s >= mats.Length || !mats[s] || !mats[s].name.StartsWith(material, System.StringComparison.Ordinal)) continue;
                    var tri = src.GetTriangles(s);
                    for (int k = 0; k + 2 < tri.Length && !any; k += 3)
                    {
                        var w = l2w.MultiplyPoint3x4((verts[tri[k]] + verts[tri[k + 1]] + verts[tri[k + 2]]) / 3f);
                        var l = inv * (w - cut.origin); l.y = w.y;
                        any = l.x > cut.min.x + 0.01f && l.x < cut.max.x - 0.01f && l.y > cut.min.y + 0.01f && l.y < cut.max.y - 0.01f && l.z > cut.min.z + 0.01f && l.z < cut.max.z - 0.01f;
                    }
                }
                if (!any) continue;
                var next = cut.Cut(src, mf.transform.localToWorldMatrix, out int removed, out _, sub => sub < mats.Length && mats[sub] && mats[sub].name.StartsWith(material, System.StringComparison.Ordinal));
                if (removed == 0) { Object.DestroyImmediate(next); continue; }
                string name = src.name.Contains("_boundary_corrected") ? src.name : src.name + "_boundary_corrected";
                next.name = name;
                string path = GateDir + "/" + name + ".asset";
                Directory.CreateDirectory(GateDir);
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved) { EditorUtility.CopySerialized(next, saved); Object.DestroyImmediate(next); next = saved; }
                else AssetDatabase.CreateAsset(next, path);
                mf.sharedMesh = next;
                foreach (var mc in mf.GetComponents<MeshCollider>()) mc.sharedMesh = next;
                EditorUtility.SetDirty(mf);
                Report.Add("  approved divider " + id + ": " + removed + " triangles removed from " + meshName + " (saved scene)");
            }
            Physics.SyncTransforms();
        }

        static readonly HashSet<string> DividerMeshes = new HashSet<string>();
        const string PairDividerName = "Two-lot divider ";

        /// <summary>The old garden fence where a two-lot house would stand on lots a and b: its triangles (whole triangles whose
        /// centre lies in one of the boxes) move out of the merged meshes into objects of their own beside them, which the pair's
        /// yard shows or hides (SidHousing.ApplyCover: hidden only while the two-lot house stands).  The merged mesh keeps the
        /// rest, saved under GateDir.  Idempotent: the pieces made on an earlier run are found by name and reused.</summary>
        static List<GameObject> PairDividers(SidHousePlot a, SidHousePlot b, List<(Vector3 c, Vector3 half, Quaternion q)> boxes)
        {
            var town = GameObject.Find("Sidney (town)");
            var made = new List<GameObject>();
            if (!town) return made;
            string key = PairDividerName + string.Join("+", new[] { a.id, b.id }.OrderBy(s => s, System.StringComparer.Ordinal));
            made.AddRange(town.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith(key, System.StringComparison.Ordinal)).Select(t => t.gameObject));
            if (boxes == null || boxes.Count == 0) return made;
            bool Inside(Vector3 w) => boxes.Any(box => { var l = Quaternion.Inverse(box.q) * (w - box.c); return Mathf.Abs(l.x) < box.half.x && Mathf.Abs(l.z) < box.half.z && Mathf.Abs(l.y) < box.half.y; });
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true).ToList())
            {
                var src = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>();
                if (!src || !src.isReadable || !mr || mf.name.StartsWith(PairDividerName, System.StringComparison.Ordinal)) continue;
                bool boundaryMesh = mf.name.Contains("WhiteBoundar") || mf.transform.parent && mf.transform.parent.name == "White residential boundaries";
                if (!boundaryMesh && !mf.name.StartsWith("Ground_", System.StringComparison.Ordinal)) continue;
                var mats = mr.sharedMaterials; var v = src.vertices; var l2w = mf.transform.localToWorldMatrix;
                var keep = new List<int[]>(); var take = new List<List<int>>(); int taken = 0;
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    var tri = src.GetTriangles(s); var k = new List<int>(tri.Length); var t = new List<int>();
                    string matName = s < mats.Length && mats[s] ? mats[s].name : "";
                    bool fence = boundaryMesh || matName.Contains("Boundary") || matName.Contains("Fence") || matName.Contains("Picket");
                    for (int i = 0; i + 2 < tri.Length; i += 3)
                    {
                        bool inBox = fence && Inside(l2w.MultiplyPoint3x4((v[tri[i]] + v[tri[i + 1]] + v[tri[i + 2]]) / 3f));
                        (inBox ? t : k).AddRange(new[] { tri[i], tri[i + 1], tri[i + 2] });
                    }
                    keep.Add(k.ToArray()); take.Add(t); taken += t.Count / 3;
                }
                if (taken == 0) continue;
                // the merged mesh without them
                var rest = Object.Instantiate(src); rest.name = src.name.Contains("_pairs") ? src.name : src.name + "_pairs";
                for (int s = 0; s < keep.Count; s++) rest.SetTriangles(keep[s], s);
                rest.RecalculateBounds();
                Directory.CreateDirectory(GateDir);
                string path = GateDir + "/" + rest.name + ".asset";
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved) { EditorUtility.CopySerialized(rest, saved); Object.DestroyImmediate(rest); rest = saved; } else AssetDatabase.CreateAsset(rest, path);
                // the fence pieces, as an object of their own in the same place, with the same materials and collision
                var nrm = src.normals; var col = src.colors; var uv = src.uv;
                var remap = new Dictionary<int, int>(); var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pc = new List<Color>(); var pu = new List<Vector2>();
                var subs = new List<List<int>>(); var subMats = new List<Material>();
                for (int s = 0; s < take.Count; s++)
                {
                    if (take[s].Count == 0) continue;
                    var list = new List<int>();
                    foreach (int i in take[s])
                    {
                        if (!remap.TryGetValue(i, out int o)) { o = pv.Count; remap[i] = o; pv.Add(v[i]); if (nrm.Length == v.Length) pn.Add(nrm[i]); if (col.Length == v.Length) pc.Add(col[i]); if (uv.Length == v.Length) pu.Add(uv[i]); }
                        list.Add(o);
                    }
                    subs.Add(list); subMats.Add(s < mats.Length ? mats[s] : null);
                }
                var piece = new Mesh { name = key + " " + mf.name, indexFormat = IndexFormat.UInt32 };
                piece.SetVertices(pv); if (pn.Count > 0) piece.SetNormals(pn); if (pc.Count > 0) piece.SetColors(pc); if (pu.Count > 0) piece.SetUVs(0, pu);
                piece.subMeshCount = subs.Count; for (int s = 0; s < subs.Count; s++) piece.SetTriangles(subs[s], s);
                piece.RecalculateBounds();
                string piecePath = GateDir + "/" + San(key + " " + mf.name) + ".asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(piecePath)) AssetDatabase.DeleteAsset(piecePath);
                AssetDatabase.CreateAsset(piece, piecePath);
                var go = new GameObject(key + " · " + mf.name);
                go.transform.SetParent(mf.transform.parent, false);
                go.transform.localPosition = mf.transform.localPosition; go.transform.localRotation = mf.transform.localRotation; go.transform.localScale = mf.transform.localScale;
                go.layer = mf.gameObject.layer;
                go.AddComponent<MeshFilter>().sharedMesh = piece;
                var pr = go.AddComponent<MeshRenderer>(); pr.sharedMaterials = subMats.ToArray(); pr.shadowCastingMode = mr.shadowCastingMode; pr.receiveShadows = mr.receiveShadows;
                if (mf.GetComponent<MeshCollider>()) go.AddComponent<MeshCollider>().sharedMesh = piece;
                mf.sharedMesh = rest;
                foreach (var mc in mf.GetComponents<MeshCollider>()) mc.sharedMesh = rest;
                EditorUtility.SetDirty(mf);
                made.Add(go);
                Report.Add("    " + taken + " fence triangles of " + mf.name + " now make way for a two-lot house on " + a.id + " + " + b.id + " (" + go.name + ")");
            }
            Physics.SyncTransforms();
            return made;
        }
        /// <summary>Report where the old garden dividers run inside a lot (its frame as ResidentialPlot makes it: the frame
        /// sidney_plots.json "approvedBoundaryCuts" entries are written in), per mesh and material.</summary>
        static void DividerExtent(SidHousePlot plot)
        {
            var town = GameObject.Find("Sidney (town)"); if (!town) return;
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>();
                bool boundaryMesh = mf.name.Contains("WhiteBoundar") || mf.transform.parent && mf.transform.parent.name == "White residential boundaries";
                if (!mesh || !mesh.isReadable || !mr || !boundaryMesh && !mf.name.StartsWith("Ground_", System.StringComparison.Ordinal) || mf.name.StartsWith(PairDividerName, System.StringComparison.Ordinal)) continue;
                var v = mesh.vertices; var m = mf.transform.localToWorldMatrix; var mats = mr.sharedMaterials;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    string matName = s < mats.Length && mats[s] ? mats[s].name : "";
                    if (!boundaryMesh && !(matName.Contains("Boundary") || matName.Contains("Fence") || matName.Contains("Picket"))) continue;
                    var tri = mesh.GetTriangles(s); int n = 0; var lo = Vector3.one * 1e9f; var hi = -lo;
                    for (int k = 0; k + 2 < tri.Length; k += 3)
                    {
                        var w = m.MultiplyPoint3x4((v[tri[k]] + v[tri[k + 1]] + v[tri[k + 2]]) / 3f);
                        var l = plot.Local(w);
                        if (Mathf.Abs(l.x) > plot.size.x / 2 - 0.3f || Mathf.Abs(l.y) > plot.size.y / 2 + 2f) continue;
                        n++; lo = Vector3.Min(lo, new Vector3(l.x, w.y, l.y)); hi = Vector3.Max(hi, new Vector3(l.x, w.y, l.y));
                    }
                    if (n > 0) Report.Add("    divider in " + plot.id + "'s own frame: " + mf.name + " / " + matName + ": " + n + " triangles, x " + lo.x.ToString("F2") + ".." + hi.x.ToString("F2")
                        + ", z " + lo.z.ToString("F2") + ".." + hi.z.ToString("F2") + ", y " + lo.y.ToString("F2") + ".." + hi.y.ToString("F2"));
                }
            }
        }
        /// <summary>Triangles of the old town's garden dividers (the merged white boundaries, and fence materials in the
        /// ground chunks) whose centre lies in this box.</summary>
        static int Dividers((Vector3 c, Vector3 half, Quaternion q) box)
        {
            var town = GameObject.Find("Sidney (town)"); if (!town) return 0;
            var inv = Quaternion.Inverse(box.q);
            var aabb = new Bounds(box.c, Vector3.zero);
            foreach (var sx in new[] { -1f, 1f }) foreach (var sy in new[] { -1f, 1f }) foreach (var sz in new[] { -1f, 1f })
                aabb.Encapsulate(box.c + box.q * Vector3.Scale(box.half, new Vector3(sx, sy, sz)));
            int n = 0; DividerMeshes.Clear();
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>();
                if (!mesh || !mesh.isReadable || !mr || !mr.bounds.Intersects(aabb) || mf.name.StartsWith(PairDividerName, System.StringComparison.Ordinal)) continue;
                bool boundaryMesh = mf.name.Contains("WhiteBoundar") || mf.transform.parent && mf.transform.parent.name == "White residential boundaries";
                if (!boundaryMesh && !mf.name.StartsWith("Ground_", System.StringComparison.Ordinal)) continue;
                var v = mesh.vertices; var m = mf.transform.localToWorldMatrix; var mats = mr.sharedMaterials;
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    string matName = s < mats.Length && mats[s] ? mats[s].name : "";
                    if (!boundaryMesh && !(matName.Contains("Boundary") || matName.Contains("Fence") || matName.Contains("Picket"))) continue;
                    var tri = mesh.GetTriangles(s);
                    for (int k = 0; k + 2 < tri.Length; k += 3)
                    {
                        var w = m.MultiplyPoint3x4((v[tri[k]] + v[tri[k + 1]] + v[tri[k + 2]]) / 3f);
                        var l = inv * (w - box.c);
                        if (Mathf.Abs(l.x) < box.half.x && Mathf.Abs(l.z) < box.half.z && Mathf.Abs(l.y) < box.half.y) { n++; DividerMeshes.Add(mf.name + "/" + matName); }
                    }
                }
            }
            return n;
        }

        /// <summary>Residential lots are made from the house standing on them (ResidentialPlot: the id is its position).  A lot
        /// whose house is gone (a two-lot house next door took its ground) is removed with its interior; a lot whose house
        /// moved (House 2 now stands across two old lots) is made again from it: a new id, its frame from the data's
        /// boundary adjustment, the scene checks, a garden gate, its interior below the town, and the yard pieces of the old
        /// lots it covers.  Saves follow the new id through sidney_plots.json "renamedPlots" (SidHousing.Migrate).</summary>
        static void ReplotMovedHouses(SidHousing housing, Transform root, Dictionary<string, object> data, List<SidHouseType> types, Surroundings world, Plan cottagePlan)
        {
            var adjustments = BoundaryAdjustments(data);
            var orphans = new List<SidHousePlot>();
            foreach (var p in housing.plots.Where(p => p.id.StartsWith("R_", System.StringComparison.Ordinal) && !p.existingHouse).ToList())
            {
                orphans.Add(p);
                if (p.room) Object.DestroyImmediate(p.room.gameObject);
                housing.plots.Remove(p);
                Report.Add("  " + p.id + " (" + p.label + ") removed: its house is gone (its ground is part of a two-lot house)");
            }
            for (int i = 0; i < housing.plots.Count; i++)
            {
                var old = housing.plots[i];
                if (!old.existingHouse || !old.id.StartsWith("R_", System.StringComparison.Ordinal)) continue;
                var fresh = ResidentialPlot(old.existingHouse);
                if (fresh.id == old.id) continue;
                var original = new SidHousePlot { id = fresh.id, center = fresh.center, size = fresh.size, yaw = fresh.yaw };
                ApplyBoundaryAdjustment(fresh, adjustments);
                foreach (var from in orphans.Concat(new[] { old }).Where(o => o == old || fresh.Contains(new Vector3(o.center.x, 0, o.center.y), 0.5f)))
                {
                    fresh.existingYard.AddRange(from.existingYard.Where(g => g && !fresh.existingYard.Contains(g)));
                    fresh.buildOnlyYard.AddRange(from.buildOnlyYard.Where(g => g && !fresh.buildOnlyYard.Contains(g)));
                }
                AssignBuildOnlyYard(fresh, types, data);
                old.existingHouse.SetActive(false); Physics.SyncTransforms();
                bool ok = CheckPlot(fresh, types, world);
                old.existingHouse.SetActive(true);
                foreach (var yard in fresh.existingYard) if (yard) yard.SetActive(true);
                Physics.SyncTransforms();
                if (!ok) { Report.Add("  " + old.id + " → " + fresh.id + ": the new lot did not pass the checks; the old lot stays (review)"); continue; }
                foreach (var t in types.Where(t => t.lots > 1 && fresh.types.Contains(t.id)))
                {
                    int dividers = Dividers(HouseBox(fresh, t, fresh.groundY, 0.05f)) + Dividers(DriveBox(fresh, t, fresh.groundY));
                    Report.Add("  " + fresh.id + ": " + (dividers == 0 ? "no old garden divider where " + t.id + " would stand" : "WARNING " + dividers + " triangles of an old garden divider where " + t.id + " would stand"));
                }
                // clear of every other room below the town (the old lot's own interior goes)
                var otherRooms = Object.FindObjectsByType<SidRoom>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(r => r != old.room && !orphans.Any(o => o.room == r)).Select(RoomBounds).ToList();
                float y = RoomY(fresh, otherRooms, housing.plots.Where(p => p != old && p.room).Select(p => RoomVolume(p, p.room.transform.position.y)).ToList());
                if (float.IsNaN(y)) { Report.Add("  " + fresh.id + ": no free height for its interior; the old lot stays (review)"); continue; }
                original.groundY = fresh.groundY; original.types = fresh.types;
                CutGate(original, types);
                if (old.room) Object.DestroyImmediate(old.room.gameObject);
                BuildInterior(root, fresh, y, new List<Plan> { cottagePlan });
                housing.plots[i] = fresh;
                Report.Add("  " + old.id + " (" + old.label + ") is now " + fresh.id + " (" + fresh.label + "): " + fresh.size.x.ToString("F1") + " x " + fresh.size.y.ToString("F1") + " m, houses " + string.Join("/", fresh.types));
            }
            housing.renamed = (data.L("renamedPlots") ?? new List<object>()).OfType<Dictionary<string, object>>().Select(r => new SidPlotRename { from = r.S("from"), to = r.S("to") }).ToList();
            foreach (var r in housing.renamed)
                Report.Add("  renamed " + r.from + " → " + r.to + (housing.plots.Any(p => p.id == r.to) ? "" : " (WARNING: no lot " + r.to + ")"));
        }

        /// <summary>A room's extent below the town (as Surroundings measures the rooms).</summary>
        static Bounds RoomBounds(SidRoom r)
        {
            var b = new Bounds(r.transform.position, Vector3.zero); bool any = false;
            foreach (var rr in r.GetComponentsInChildren<Renderer>(true)) { if (rr.bounds.size.sqrMagnitude < 1e-6f || rr.bounds.size.x > 60) continue; if (!any) { b = rr.bounds; any = true; } else b.Encapsulate(rr.bounds); }
            return b;
        }

        /// <summary>House 2's rooms (the Design Team's House2: groundflooroverview.png, secondflooroverview.png, lr.png,
        /// k.png, g.png, garage.png, b.png, sr.png), shown room by room like House 1 (SidRoomView).  Two storeys and a garage:
        /// the ground floor (living room, kitchen, the gallery with the staircase), the garage beside it through a door in
        /// the gallery, and upstairs (bedroom, stitching room, upstairs hall).  The floors are laid out side by side in the
        /// frame, not stacked (only the room you are in is ever drawn): the ground floor in front, the upper floor behind
        /// it.  E at the foot of the stairs takes you up to the upstairs hall, E at the stair head back down.  Openings
        /// match the facade (interior x = -model x of cozy_house_13, WIN-3).  Frame: x to the right as you walk in, z to the
        /// back, origin in the middle of the room slot below the lot (the same volume as every interior).</summary>
        static class HouseTwo
        {
            public const string Kind = "house2";
            const float H = Template.H, T = Template.T, PT = Template.PT;
            // ground floor block, partitions, garage block, upper floor block
            const float X0 = -6.4f, X1 = 2.5f, G0 = -10.0f, G1 = -0.9f, PX = -1.4f, PZ = -4.9f;
            const float GX0 = 2.8f, GX1 = 6.4f, GZ0 = -9.7f, GZ1 = -3.0f;
            const float U0 = 0.9f, U1 = 10.0f, UZ = 5.45f, UX = -1.05f;
            const float WinBottom = 0.75f, WinTop = 2.2f, UpBottom = 0.8f, UpTop = 2.1f, DoorTop = 2.2f, InnerTop = 2.1f, GarageTop = 2.3f;
            // the staircase: along the gallery's right wall, rising to the back; its well upstairs in the hall
            const float StX0 = 0.9f, StX1 = 2.5f, StZ0 = -4.9f, StZ1 = -0.9f; const int Steps = 14;
            static readonly Rect Well = Rect.MinMaxRect(StX0, 6.0f, StX1, U1);
            const float TvZ = -8.2f;
            public const int Living = 0, Kitchen = 1, Gallery = 2, Garage = 3, Bedroom = 4, Stitching = 5, Hall = 6;
            public static readonly Rect[] Rooms =
            {
                Rect.MinMaxRect(X0, G0, PX - PT / 2, PZ - PT / 2), Rect.MinMaxRect(X0, PZ + PT / 2, PX - PT / 2, G1), Rect.MinMaxRect(PX + PT / 2, G0, X1, G1),
                Rect.MinMaxRect(GX0, GZ0, GX1, GZ1),
                Rect.MinMaxRect(X0, U0, X1, UZ - PT / 2), Rect.MinMaxRect(X0, UZ + PT / 2, UX - PT / 2, U1), Rect.MinMaxRect(UX + PT / 2, UZ + PT / 2, X1, U1),
            };
            public static readonly string[] RoomNames = { "Living room", "Kitchen", "Gallery", "Garage", "Bedroom", "Stitching room", "Upstairs hall" };
            static readonly Rect[] Blocks = { Rect.MinMaxRect(X0, G0, X1, G1), Rect.MinMaxRect(GX0, GZ0, GX1, GZ1), Rect.MinMaxRect(X0, U0, X1, U1) };

            /// <summary>The inner doors: the wall they are in (axis z: the leaf runs along x, in a wall at z = at), the span along
            /// that wall, the wall's thickness, and the rooms on its low and high side.</summary>
            struct InnerDoor { public bool alongX; public float at, s0, s1, thick; public int low, high; }
            static readonly InnerDoor[] Doors =
            {
                new InnerDoor { alongX = true, at = PZ, s0 = -3.4f, s1 = -2.5f, thick = PT, low = Living, high = Kitchen },
                new InnerDoor { alongX = false, at = PX, s0 = -6.4f, s1 = -5.5f, thick = PT, low = Living, high = Gallery },
                new InnerDoor { alongX = false, at = PX, s0 = -3.9f, s1 = -3.0f, thick = PT, low = Kitchen, high = Gallery },
                new InnerDoor { alongX = false, at = (X1 + GX0) / 2, s0 = -8.2f, s1 = -7.3f, thick = GX0 - X1, low = Gallery, high = Garage },
                new InnerDoor { alongX = true, at = UZ, s0 = -3.9f, s1 = -3.0f, thick = PT, low = Bedroom, high = Stitching },
                new InnerDoor { alongX = true, at = UZ, s0 = -0.2f, s1 = 0.7f, thick = PT, low = Bedroom, high = Hall },
            };

            static readonly Color Peach = H("#F2C9A2"), GarageWall = H("#F0C9A0"), Ceiling = H("#F7DDC6"), Trim = H("#FFF8EF"), Floor = H("#B9662F"), FloorLine = H("#9A5226"),
                Door = H("#9A5A2E"), DoorDark = H("#7E4824"), Brass = H("#D9B45A"), Tv = H("#3A2F2B"), Screen = H("#121214"), Console = H("#7A5034"),
                Concrete = H("#A9A39B"), Teal = H("#4E6468"), Iron = H("#6E6A66"), Riser = H("#F6EEDF"), Tread = H("#A9592A");
            static readonly Vector3[] Lights = { new Vector3(-3.9f, 0, -7.5f), new Vector3(-3.9f, 0, -2.9f), new Vector3(0.4f, 0, -6.6f), new Vector3(4.6f, 0, -6.3f),
                new Vector3(-2.0f, 0, 3.1f), new Vector3(-3.7f, 0, 7.8f), new Vector3(0.0f, 0, 7.6f) };

            public static readonly Rect[] KeepClear = KeepClearAreas().ToArray();
            static IEnumerable<Rect> KeepClearAreas()
            {
                yield return new Rect(-0.9f, G0, 1.8f, 1.4f);                                 // in from the front door
                yield return new Rect(-0.45f, G0 + 1.4f, 0.9f, 3.6f);                         // the gallery to its doors and the stairs
                foreach (var d in Doors)
                {
                    float a = Mathf.Min(d.s0, d.s1) - 0.1f, b = Mathf.Max(d.s0, d.s1) + 0.1f, w = d.thick / 2 + 1.0f;
                    yield return d.alongX ? Rect.MinMaxRect(a, d.at - w, b, d.at + w) : Rect.MinMaxRect(d.at - w, a, d.at + w, b);
                }
                yield return Rect.MinMaxRect(StX0 - 0.1f, StZ0 - 1.1f, StX1, StZ1);           // the stairs and their foot
                yield return Rect.MinMaxRect(Well.xMin - 0.1f, Well.yMin, Well.xMax, Well.yMax); // the stairwell
                yield return Rect.MinMaxRect(-0.5f, 8.7f, StX0, U1);                          // the stair head
                yield return Rect.MinMaxRect(-0.85f, G1 - 1.0f, 0.65f, G1);                   // the French doors
                yield return Rect.MinMaxRect(PX - PT / 2 - 0.5f, TvZ - 0.85f, PX - PT / 2, TvZ + 0.85f);   // the TV console
                yield return Rect.MinMaxRect(3.25f, GZ0, 5.95f, GZ0 + 0.6f);                 // inside the garage door
            }
            static readonly Vector3 Arrive = new Vector3(0, 0.05f, G0 + 1.45f), ExitDoor = new Vector3(0, 1.0f, G0 + 0.45f);

            // gap kinds: 0 front door, 1 window, 2 inner door (shut; E takes you through), 3 glazed French doors (shut), 5 garage door (shut)
            public static List<Template.Wall> Walls() => WallsWithJunctions().Select(w => w.wall).ToList();
            static List<(Template.Wall wall, float[] junctions, int junctionSide)> WallsWithJunctions()
            {
                var list = new List<(Template.Wall, float[], int)>();
                Template.Wall W(string name, Vector2 a, Vector2 u, Vector2 n, float len, float thick = T, bool partition = false)
                    => new Template.Wall { name = name, a = a, u = u, n = n, len = len, thick = thick, partition = partition };
                // ground floor
                var front = W("Front", new Vector2(X0, G0), Vector2.right, Vector2.up, X1 - X0);
                front.gaps.Add((1.05f, 2.75f, WinBottom, WinTop, 1)); front.gaps.Add((5.8f, 7.0f, 0, DoorTop, 0)); front.gaps.Add((7.6f, 8.4f, WinBottom, WinTop, 1));
                list.Add((front, new[] { PX - X0 }, 0));
                var back = W("Back", new Vector2(X0, G1), Vector2.right, Vector2.down, X1 - X0);
                back.gaps.Add((1.35f, 3.05f, WinBottom, WinTop, 1)); back.gaps.Add((5.55f, 7.05f, 0, DoorTop, 3));
                list.Add((back, new[] { PX - X0 }, 0));
                var left = W("Left", new Vector2(X0, G0), Vector2.up, Vector2.right, G1 - G0);
                left.gaps.Add((1.9f, 3.1f, WinBottom, WinTop, 1));
                list.Add((left, new[] { PZ - G0 }, 0));
                var right = W("Right", new Vector2(X1, G0), Vector2.up, Vector2.left, G1 - G0);
                right.gaps.Add((-8.2f - G0, -7.3f - G0, 0, InnerTop, 2));
                list.Add((right, new float[0], 0));
                var px = W("Partition X", new Vector2(PX + PT / 2, G0), Vector2.up, Vector2.right, G1 - G0, PT, true);
                px.gaps.Add((-6.4f - G0, -5.5f - G0, 0, InnerTop, 2)); px.gaps.Add((-3.9f - G0, -3.0f - G0, 0, InnerTop, 2));
                list.Add((px, new[] { PZ - G0 }, 1));
                var pz = W("Partition Z", new Vector2(X0, PZ - PT / 2), Vector2.right, Vector2.down, PX - PT / 2 - X0, PT, true);
                pz.gaps.Add((-3.4f - X0, -2.5f - X0, 0, InnerTop, 2));
                list.Add((pz, new float[0], 0));
                // the garage
                var gf = W("Garage front", new Vector2(GX0, GZ0), Vector2.right, Vector2.up, GX1 - GX0);
                gf.gaps.Add((3.25f - GX0, 5.95f - GX0, 0, GarageTop, 5));
                list.Add((gf, new float[0], 0));
                list.Add((W("Garage back", new Vector2(GX0, GZ1), Vector2.right, Vector2.down, GX1 - GX0), new float[0], 0));
                var gl = W("Garage left", new Vector2(GX0, GZ0), Vector2.up, Vector2.right, GZ1 - GZ0);
                gl.gaps.Add((-8.2f - GZ0, -7.3f - GZ0, 0, InnerTop, 2));
                list.Add((gl, new float[0], 0));
                list.Add((W("Garage right", new Vector2(GX1, GZ0), Vector2.up, Vector2.left, GZ1 - GZ0), new float[0], 0));
                // upstairs
                var uf = W("Up front", new Vector2(X0, U0), Vector2.right, Vector2.up, X1 - X0);
                uf.gaps.Add((-5.2f - X0, -3.2f - X0, UpBottom, UpTop, 1)); uf.gaps.Add((1.1f - X0, 1.9f - X0, UpBottom, UpTop, 1));
                list.Add((uf, new float[0], 0));
                var ub = W("Up back", new Vector2(X0, U1), Vector2.right, Vector2.down, X1 - X0);
                ub.gaps.Add((-4.6f - X0, -3.0f - X0, UpBottom, UpTop, 1)); ub.gaps.Add((0.0f - X0, 0.8f - X0, UpBottom, UpTop, 1));
                list.Add((ub, new[] { UX - X0 }, 0));
                var ul = W("Up left", new Vector2(X0, U0), Vector2.up, Vector2.right, U1 - U0);
                ul.gaps.Add((7.35f - U0, 8.55f - U0, UpBottom, UpTop, 1));
                list.Add((ul, new[] { UZ - U0 }, 0));
                list.Add((W("Up right", new Vector2(X1, U0), Vector2.up, Vector2.left, U1 - U0), new[] { UZ - U0 }, 0));
                var uz = W("Partition UZ", new Vector2(X0, UZ - PT / 2), Vector2.right, Vector2.down, X1 - X0, PT, true);
                uz.gaps.Add((-3.9f - X0, -3.0f - X0, 0, InnerTop, 2)); uz.gaps.Add((-0.2f - X0, 0.7f - X0, 0, InnerTop, 2));
                list.Add((uz, new[] { UX - X0 }, 1));
                list.Add((W("Partition UX", new Vector2(UX + PT / 2, UZ + PT / 2), Vector2.up, Vector2.right, U1 - (UZ + PT / 2), PT, true), new float[0], 0));
                return list;
            }

            /// <summary>Each inner door from both sides (its E prompt, where it lets you in, facing away from the door, and the
            /// two rooms), then the stairs: up from the gallery to the upstairs hall, down from the stair head.</summary>
            static IEnumerable<(Vector3 at, Vector3 to, float yaw, int from, int into, string verb)> InnerDoors()
            {
                foreach (var d in Doors)
                {
                    float m = (d.s0 + d.s1) / 2, lo = d.at - d.thick / 2, hi = d.at + d.thick / 2;
                    if (d.alongX)
                    {
                        yield return (new Vector3(m, 1.0f, lo - 0.35f), new Vector3(m, 0.05f, hi + 0.75f), 0f, d.low, d.high, null);
                        yield return (new Vector3(m, 1.0f, hi + 0.35f), new Vector3(m, 0.05f, lo - 0.75f), 180f, d.high, d.low, null);
                    }
                    else
                    {
                        yield return (new Vector3(lo - 0.35f, 1.0f, m), new Vector3(hi + 0.75f, 0.05f, m), 90f, d.low, d.high, null);
                        yield return (new Vector3(hi + 0.35f, 1.0f, m), new Vector3(lo - 0.75f, 0.05f, m), 270f, d.high, d.low, null);
                    }
                }
                yield return (new Vector3((StX0 + StX1) / 2, 1.0f, StZ0 - 0.4f), new Vector3(0.2f, 0.05f, 8.3f), 180f, Gallery, Hall, "Go upstairs");
                yield return (new Vector3(0.35f, 1.0f, 9.45f), new Vector3((StX0 + StX1) / 2, 0.05f, StZ0 - 1.05f), 180f, Hall, Gallery, "Go downstairs");
            }

            public static Plan ToPlan(List<Piece> pieces)
            {
                var p = new Plan { kind = Kind, houseType = Kind, pieces = pieces, hw = 6.55f, hd = 10.15f, h = H, roomView = true,
                    rooms = Rooms, roomNames = RoomNames, keepClear = KeepClear, arrive = Arrive, exitDoor = ExitDoor, walls = Walls() };
                foreach (var l in Lights) p.lights.Add((new Vector3(l.x, H - 0.6f, l.z), 6f));
                // the French doors to the garden behind (rear.png): in a step inside them, facing into the gallery; out by them
                p.backArrive = new Vector3(-0.1f, 0.05f, G1 - 1.3f); p.backArriveYaw = 180f; p.backExit = new Vector3(-0.1f, 1.0f, G1 - 0.45f);
                // the garage: "Open garage" by its door (out into the real garage); in from the real garage by the gallery door
                p.garageInside = new Vector3(4.6f, 1.0f, GZ0 + 0.8f); p.garageArrive = new Vector3(GX0 + 0.75f, 0.05f, -7.75f); p.garageArriveYaw = 90f;
                foreach (var (at, to, yaw, from, into, verb) in InnerDoors()) { p.innerDoors.Add((at, to, yaw, from, into)); p.innerDoorVerbs.Add(verb); }
                // walls, partitions (their doors are shut), floors and ceilings of the three blocks
                foreach (var b in Blocks)
                {
                    p.solids.Add((new Vector3(b.center.x, H / 2, b.yMin - T / 2), new Vector3(b.width + 2 * T, H, T), "Wall"));
                    p.solids.Add((new Vector3(b.center.x, H / 2, b.yMax + T / 2), new Vector3(b.width + 2 * T, H, T), "Wall"));
                    p.solids.Add((new Vector3(b.xMin - T / 2, H / 2, b.center.y), new Vector3(T, H, b.height), "Wall"));
                    p.solids.Add((new Vector3(b.xMax + T / 2, H / 2, b.center.y), new Vector3(T, H, b.height), "Wall"));
                    p.solids.Add((new Vector3(b.center.x, -0.06f, b.center.y), new Vector3(b.width + 2 * T, 0.12f, b.height + 2 * T), "Floor"));
                    p.solids.Add((new Vector3(b.center.x, H + 0.06f, b.center.y), new Vector3(b.width + 2 * T, 0.12f, b.height + 2 * T), "Ceiling"));
                }
                p.solids.Add((new Vector3(PX, H / 2, (G0 + G1) / 2), new Vector3(PT, H, G1 - G0), "Wall"));
                p.solids.Add((new Vector3((X0 + PX) / 2, H / 2, PZ), new Vector3(PX - X0, H, PT), "Wall"));
                p.solids.Add((new Vector3((X0 + X1) / 2, H / 2, UZ), new Vector3(X1 - X0, H, PT), "Wall"));
                p.solids.Add((new Vector3(UX, H / 2, (UZ + U1) / 2), new Vector3(PT, H, U1 - UZ), "Wall"));
                p.solids.Add((new Vector3((StX0 + StX1) / 2, H / 2, (StZ0 + StZ1) / 2), new Vector3(StX1 - StX0, H, StZ1 - StZ0), "Stairs"));
                p.solids.Add((new Vector3(Well.center.x, 0.5f, Well.center.y), new Vector3(Well.width, 1.0f, Well.height), "Stairwell"));
                p.solids.Add((new Vector3(PX - PT / 2 - 0.25f, 0.7f, TvZ), new Vector3(0.5f, 1.4f, 1.6f), "TV console"));
                p.shots.Add(("living", new Vector3(-1.9f, 1.6f, -5.4f), new Vector3(-5.0f, 0.9f, -8.6f)));
                p.shots.Add(("gallery", new Vector3(-0.8f, 1.6f, -9.2f), new Vector3(1.6f, 1.4f, -2.6f)));
                p.shots.Add(("kitchen", new Vector3(-1.9f, 1.6f, -4.4f), new Vector3(-4.6f, 1.2f, -1.2f)));
                p.shots.Add(("garage", new Vector3(3.3f, 1.6f, -3.6f), new Vector3(4.6f, 1.2f, -9.6f)));
                p.shots.Add(("bedroom", new Vector3(1.8f, 1.6f, 5.0f), new Vector3(-4.6f, 1.0f, 1.2f)));
                p.shots.Add(("stitching", new Vector3(-1.6f, 1.6f, 6.0f), new Vector3(-4.6f, 1.0f, 9.6f)));
                p.shots.Add(("hall", new Vector3(-0.6f, 1.6f, 6.0f), new Vector3(1.8f, 0.2f, 9.0f)));
                return p;
            }

            static float Dist(Rect r, float x, float z)
            {
                float dx = Mathf.Max(0, Mathf.Max(r.xMin - x, x - r.xMax)), dz = Mathf.Max(0, Mathf.Max(r.yMin - z, z - r.yMax));
                return Mathf.Sqrt(dx * dx + dz * dz);
            }
            /// <summary>The rooms a triangle belongs to: the room its centre is in or nearest to, and any other room as near.</summary>
            static int TriRooms(Vector3 a, Vector3 b, Vector3 c)
            {
                var m = (a + b + c) / 3;
                var d = Rooms.Select(r => Dist(r, m.x, m.z)).ToArray();
                float min = d.Min(); int mask = 0;
                for (int i = 0; i < d.Length; i++) if (d[i] <= min + 0.03f) mask |= 1 << i;
                return mask;
            }
            /// <summary>A room's floor (or ceiling) slab: out to the middle of each partition and under the outer walls.</summary>
            static Rect Cell(Rect r)
            {
                var block = Blocks.First(b => b.xMin <= r.center.x && b.xMax >= r.center.x && b.yMin <= r.center.y && b.yMax >= r.center.y);
                float E(float edge, float outer, float sign) => Mathf.Abs(edge - outer) < 0.01f ? edge + sign * T : edge + sign * PT / 2;
                return Rect.MinMaxRect(E(r.xMin, block.xMin, -1), E(r.yMin, block.yMin, -1), E(r.xMax, block.xMax, 1), E(r.yMax, block.yMax, 1));
            }
            /// <summary>A room's slab pieces: the cell, less the stairwell in the upstairs hall.</summary>
            static IEnumerable<Rect> Slabs(int room)
            {
                var c = Cell(Rooms[room]);
                if (room != Hall) { yield return c; yield break; }
                yield return Rect.MinMaxRect(c.xMin, c.yMin, Well.xMin, c.yMax);
                yield return Rect.MinMaxRect(Well.xMin, c.yMin, c.xMax, Well.yMin);
            }

            /// <summary>Every shared mesh of House 2's rooms (built once per install, under GenDir/House2), each split into one
            /// mesh per room (or set of rooms) for SidRoomView, and the backdrop each room stands on.</summary>
            public static List<Piece> Build()
            {
                string dir = GenDir + "/House2";
                if (AssetDatabase.IsValidFolder(dir)) AssetDatabase.DeleteAsset(dir);
                Directory.CreateDirectory(dir); AssetDatabase.Refresh();
                var pieces = new List<Piece>();
                void Save(string name, Mesh whole, Material mat, bool shadows, bool wall, Vector3 inward, bool ceiling, int rooms)
                {
                    var parts = rooms != 0 ? new List<(int, Mesh)> { (rooms, whole) } : SplitByRoom(whole);
                    foreach (var (mask, mesh) in parts)
                    {
                        string label = parts.Count == 1 && rooms != 0 ? name : name + " · " + string.Join("+", Enumerable.Range(0, Rooms.Length).Where(i => (mask & (1 << i)) != 0).Select(i => RoomNames[i]));
                        mesh.name = "Housing House2 " + label;
                        string path = dir + "/" + San(label.Replace("·", " ").Replace("+", " ")) + ".asset";
                        if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
                        AssetDatabase.CreateAsset(mesh, path);
                        pieces.Add(new Piece { name = label, mesh = mesh, mat = mat, shadows = shadows, wall = wall, inward = inward, ceiling = ceiling, rooms = mask });
                    }
                }
                void Add(string name, SidneyPolish.MB mb, Material mat, bool shadows = true, bool wall = false, Vector3 inward = default, bool ceiling = false, int rooms = 0)
                {
                    if (mb.Count == 0) return;
                    Save(name, mb.Build("Housing House2 " + name), mat, shadows, wall, inward, ceiling, rooms);
                }
                // walls, each broken where a partition meets it so every piece faces one room
                foreach (var (w, junctions, junctionSide) in WallsWithJunctions())
                {
                    var body = new SidneyPolish.MB(); var trim = new SidneyPolish.MB(); var day = new SidneyPolish.MB();
                    var cuts = new List<float> { 0, w.len };
                    foreach (var g in w.gaps) { cuts.Add(g.s0); cuts.Add(g.s1); }
                    foreach (var j in junctions) { cuts.Add(j - PT / 2); cuts.Add(j + PT / 2); }
                    cuts = cuts.Where(c => c >= 0 && c <= w.len).Distinct().OrderBy(c => c).ToList();
                    var colour = w.name.StartsWith("Garage") ? GarageWall : Peach;
                    bool alongX = Mathf.Abs(w.u.x) > 0.5f;
                    for (int i = 0; i + 1 < cuts.Count; i++)
                    {
                        float s0 = cuts[i], s1 = cuts[i + 1], mid = (s0 + s1) / 2;
                        bool inGap = w.gaps.Any(g => mid > g.s0 && mid < g.s1);
                        var gap = w.gaps.FirstOrDefault(g => mid > g.s0 && mid < g.s1);
                        for (int side = 0; side < (w.partition ? 2 : 1); side++)
                        {
                            float w0 = w.partition ? side * w.thick / 2 : 0, w1 = w.partition ? (side + 1) * w.thick / 2 : w.thick;
                            float sa = s0, sb = s1;
                            if (!w.partition && alongX) { if (s0 == 0) sa -= T; if (s1 == w.len) sb += T; }       // close the corners
                            if (!inGap) { w.Box(body, sa, sb, 0, H, w0, w1, colour); continue; }
                            if (gap.y0 > 0) w.Box(body, sa, sb, 0, gap.y0, w0, w1, colour);
                            w.Box(body, sa, sb, gap.y1, H, w0, w1, colour);
                        }
                    }
                    for (int side = 0; side < (w.partition ? 2 : 1); side++)
                        Mouldings(w, side, side == junctionSide ? junctions : new float[0], trim, day);
                    var inward = new Vector3(w.n.x, 0, w.n.y);
                    Add("Wall " + w.name, body, plaster, wall: true, inward: inward);
                    Add("Wall " + w.name + " trim", trim, toy, wall: true, inward: inward);
                    Add("Wall " + w.name + " daylight", day, sky, false, wall: true, inward: inward);
                }
                // the inner doors, shut in their doorways: panelled leaves with a brass knob on both faces; each its own piece
                // of its wall, so the dollhouse cut-away hides it with that wall (by the wall's own plane)
                for (int di = 0; di < Doors.Length; di++)
                {
                    var d = Doors[di];
                    var leaves = new SidneyPolish.MB();
                    float lw = Mathf.Abs(d.s1 - d.s0) - 0.02f, top = InnerTop - 0.02f, m = (d.s0 + d.s1) / 2;
                    Vector3 P(float along, float y, float off) => d.alongX ? new Vector3(along, y, d.at + off) : new Vector3(d.at + off, y, along);
                    Vector3 S(float along, float y, float off) => d.alongX ? new Vector3(along, y, off) : new Vector3(off, y, along);
                    leaves.Box(P(m, (top + 0.015f) / 2, 0), S(lw, top - 0.015f, 0.05f), Door);
                    foreach (var s in new[] { -1f, 1f })
                    {
                        float face = s * 0.025f;
                        foreach (var y in new[] { 0.55f, 1.45f }) leaves.Box(P(m, y, face + s * 0.004f), S(lw - 0.26f, 0.62f, 0.008f), Door * 1.08f);
                        float knob = d.s1 - 0.1f;
                        leaves.Box(P(knob, 1.0f, face + s * 0.012f), S(0.05f, 0.14f, 0.02f), Brass);
                        leaves.Sphere(P(knob, 1.0f, face + s * 0.05f), 0.035f, Brass, 8);
                    }
                    for (int k = 0; k < 2; k++) leaves.Box(P(d.s0 + 0.02f, 0.4f + k * 1.2f, 0.03f), S(0.03f, 0.12f, 0.02f), Brass);
                    Add("Door leaf " + (di + 1), leaves, toy, wall: true, inward: d.alongX ? new Vector3(0, 0, -1) : new Vector3(-1, 0, 0));
                }
                // floors: warm boards across each room (concrete in the garage), with staggered joints
                var floor = new SidneyPolish.MB(); var garageFloor = new SidneyPolish.MB(); var mat = new SidneyPolish.MB();
                for (int i = 0; i < Rooms.Length; i++)
                {
                    var r = Rooms[i];
                    foreach (var c in Slabs(i))
                        (i == Garage ? garageFloor : floor).Box(new Vector3(c.center.x, -0.06f, c.center.y), new Vector3(c.width, 0.12f, c.height), i == Garage ? Concrete : Floor);
                    if (i == Garage)
                    {
                        garageFloor.Box(new Vector3(r.center.x, 0.0015f, r.center.y), new Vector3(r.width, 0.003f, 0.02f), Concrete * 0.85f);       // expansion joint
                        garageFloor.Box(new Vector3(r.center.x, 0.0015f, r.center.y), new Vector3(0.02f, 0.003f, r.height), Concrete * 0.85f);
                        continue;
                    }
                    int plank = 0;
                    for (float z = r.yMin + 0.19f; z < r.yMax - 0.05f; z += 0.19f, plank++)
                    {
                        if (i == Hall && z > Well.yMin - 0.02f && z < Well.yMax) { floor.Box(new Vector3((r.xMin + Well.xMin) / 2, 0.0015f, z), new Vector3(Well.xMin - r.xMin, 0.003f, 0.01f), FloorLine); continue; }
                        floor.Box(new Vector3(r.center.x, 0.0015f, z), new Vector3(r.width, 0.003f, 0.01f), FloorLine);
                        if (z + 0.19f > r.yMax) continue;
                        for (float x = r.xMin + Mathf.Repeat(plank * 1.31f, 2.6f) + 0.3f; x < r.xMax - 0.2f; x += 2.6f)
                            if (!(i == Hall && Well.Contains(new Vector2(x, z)))) floor.Box(new Vector3(x, 0.0015f, z + 0.095f), new Vector3(0.01f, 0.003f, 0.19f), FloorLine);
                    }
                }
                mat.Box(new Vector3(0, 0.006f, G0 + 0.72f), new Vector3(1.1f, 0.012f, 0.62f), H("#8E6A4C"));
                mat.Box(new Vector3(0, 0.01f, G0 + 0.72f), new Vector3(0.9f, 0.012f, 0.44f), H("#C9A27A"));
                Add("Floor", floor, boards);
                Add("Garage floor", garageFloor, toy);
                Add("Floor mat", mat, toy, false);
                // ceilings and their lights: flush round lights; a long panel light in the garage (garage.png)
                var ceil = new SidneyPolish.MB(); var rims = new SidneyPolish.MB(); var bulbs = new SidneyPolish.MB();
                for (int i = 0; i < Rooms.Length; i++) foreach (var c in Slabs(i)) ceil.Box(new Vector3(c.center.x, H + 0.06f, c.center.y), new Vector3(c.width, 0.12f, c.height), Ceiling);
                for (int i = 0; i < Lights.Length; i++)
                {
                    var l = Lights[i];
                    if (i == Garage) { rims.Box(new Vector3(l.x, H - 0.03f, l.z), new Vector3(0.7f, 0.05f, 1.5f), Trim); bulbs.Box(new Vector3(l.x, H - 0.06f, l.z), new Vector3(0.6f, 0.012f, 1.4f), Color.white); continue; }
                    rims.Cyl(new Vector3(l.x, H - 0.03f, l.z), 0.2f, 0.03f, Trim, 18);
                    bulbs.Cyl(new Vector3(l.x, H - 0.04f, l.z), 0.15f, 0.012f, Color.white, 18);
                }
                Add("Ceiling", ceil, toy, ceiling: true);
                Add("Ceiling lights", rims, toy, false, ceiling: true);
                Add("Ceiling light glow", bulbs, glow, false, ceiling: true);
                // the TV on its low console against the living room's wall by the gallery (tv.png), as House 1 has it
                var fx = new SidneyPolish.MB();
                float cxw = PX - PT / 2 - 0.25f;
                fx.Box(new Vector3(cxw, 0.29f, TvZ), new Vector3(0.46f, 0.5f, 1.6f), Console);
                fx.Box(new Vector3(cxw, 0.55f, TvZ), new Vector3(0.5f, 0.04f, 1.66f), Console * 1.08f);
                foreach (var dz in new[] { -0.4f, 0.4f }) fx.Box(new Vector3(cxw + 0.225f, 0.29f, TvZ + dz), new Vector3(0.012f, 0.36f, 0.7f), Console * 0.85f);
                foreach (var dz in new[] { -0.74f, 0.74f }) foreach (var dx in new[] { -0.18f, 0.18f }) fx.Box(new Vector3(cxw + dx, 0.02f, TvZ + dz), new Vector3(0.05f, 0.04f, 0.05f), Console * 0.7f);
                float tvW = 1.3f, tvH = 0.76f, tvY = 0.72f;
                foreach (var s in new[] { -1f, 1f })
                    fx.Box(new Vector3(cxw + 0.02f, 0.62f, TvZ + s * (tvW / 2 - 0.12f)), new Vector3(0.22f, 0.03f, 0.05f), Tv, Quaternion.Euler(0, s * 25f, 0));
                fx.Box(new Vector3(cxw + 0.02f, tvY + tvH / 2, TvZ), new Vector3(0.06f, tvH, tvW), Tv);
                fx.Box(new Vector3(cxw - 0.015f, tvY + tvH / 2 + 0.02f, TvZ), new Vector3(0.012f, tvH - 0.09f, tvW - 0.07f), Screen);
                fx.Box(new Vector3(cxw - 0.015f, tvY + 0.025f, TvZ), new Vector3(0.012f, 0.018f, 0.08f), H("#F1E2C2"));
                // the garage door's tracks, springs and the opener rail (garage.png)
                foreach (var x in new[] { 3.15f, 6.05f })
                {
                    fx.Box(new Vector3(x, 1.25f, GZ0 + 0.08f), new Vector3(0.05f, 2.5f, 0.05f), Iron);
                    fx.Box(new Vector3(x, 2.55f, GZ0 + 1.5f), new Vector3(0.05f, 0.05f, 2.9f), Iron);
                }
                fx.Box(new Vector3(4.6f, 2.48f, GZ0 + 0.12f), new Vector3(2.9f, 0.07f, 0.07f), Iron * 0.8f);
                fx.Box(new Vector3(4.6f, 2.66f, GZ0 + 2.0f), new Vector3(0.08f, 0.06f, 3.6f), Iron);
                fx.Box(new Vector3(4.6f, 2.6f, GZ0 + 3.8f), new Vector3(0.36f, 0.18f, 0.5f), H("#E8E3DA"));
                // the staircase (g.png): cream risers and stringer, warm treads, a panelled side, a newel post with a ball cap,
                // white balusters and a wooden handrail; upstairs its well with a railing and the first steps going down
                float run = (StZ1 - StZ0) / Steps, rise = H / Steps;
                var stairs = new SidneyPolish.MB();
                for (int k = 0; k < Steps; k++)
                {
                    float z0 = StZ0 + k * run, top = rise * (k + 1);
                    stairs.Box(new Vector3((StX0 + StX1) / 2, top / 2, z0 + run / 2), new Vector3(StX1 - StX0, top, run), Riser);
                    stairs.Box(new Vector3((StX0 + StX1) / 2 - 0.02f, top + 0.015f, z0 + run / 2 - 0.02f), new Vector3(StX1 - StX0 + 0.03f, 0.03f, run + 0.03f), Tread);
                    if (k % 2 == 0 && k > 0) stairs.Box(new Vector3(StX0 - 0.004f, top * 0.45f, z0 + run / 2), new Vector3(0.012f, top * 0.6f, run * 1.6f), Riser * 0.95f);   // side panels
                    foreach (var f in new[] { 0.25f, 0.75f })
                        stairs.Box(new Vector3(StX0 + 0.06f, top + 0.45f, z0 + run * f), new Vector3(0.035f, 0.9f, 0.035f), Riser);   // balusters
                }
                float railLen = Mathf.Sqrt((StZ1 - StZ0) * (StZ1 - StZ0) + H * H), ang = Mathf.Atan2(H, StZ1 - StZ0) * Mathf.Rad2Deg;
                stairs.Box(new Vector3(StX0 + 0.06f, 0.95f + H / 2, (StZ0 + StZ1) / 2), new Vector3(0.07f, 0.06f, railLen), Tread, Quaternion.Euler(-ang, 0, 0));
                stairs.Box(new Vector3(StX0 + 0.06f, 0.65f, StZ0 + 0.1f), new Vector3(0.22f, 1.3f, 0.22f), Riser);       // newel post
                stairs.Box(new Vector3(StX0 + 0.06f, 1.32f, StZ0 + 0.1f), new Vector3(0.26f, 0.05f, 0.26f), Riser * 0.96f);
                stairs.Sphere(new Vector3(StX0 + 0.06f, 1.44f, StZ0 + 0.1f), 0.1f, Riser, 10);
                // upstairs: the whole flight going down from the stair head into its well (a storey deep, peach walls with a
                // skirting, warm treads on cream risers, the floor of the gallery at the bottom), the railing round it, a newel
                var well = new SidneyPolish.MB();
                const float deep = H;
                well.Box(new Vector3(Well.center.x, -deep - 0.05f, Well.center.y), new Vector3(Well.width, 0.1f, Well.height), Floor);
                for (int k = 0; k < Steps; k++)
                {
                    float z1 = Well.yMax - k * run, top = -rise * (k + 1);
                    well.Box(new Vector3(Well.center.x, (top - deep) / 2, z1 - run / 2), new Vector3(Well.width, top + deep, run), Riser);
                    well.Box(new Vector3(Well.center.x - 0.02f, top + 0.015f, z1 - run / 2 + 0.02f), new Vector3(Well.width - 0.04f, 0.03f, run + 0.03f), Tread);
                }
                foreach (var (c, s) in new[] { (new Vector3(Well.xMin - 0.03f, -deep / 2, Well.center.y), new Vector3(0.06f, deep, Well.height)),
                    (new Vector3(Well.xMax + 0.03f, -deep / 2, Well.center.y), new Vector3(0.06f, deep, Well.height)),
                    (new Vector3(Well.center.x, -deep / 2, Well.yMin - 0.03f), new Vector3(Well.width + 0.12f, deep, 0.06f)),
                    (new Vector3(Well.center.x, -deep / 2, Well.yMax + 0.03f), new Vector3(Well.width + 0.12f, deep, 0.06f)) })
                    well.Box(c, s, Peach);
                well.Box(new Vector3(Well.xMax - 0.005f, -deep + 0.07f, Well.center.y), new Vector3(0.02f, 0.14f, Well.height), Trim);     // skirting down the well
                well.Box(new Vector3(Well.xMin + 0.005f, -deep + 0.07f, Well.center.y), new Vector3(0.02f, 0.14f, Well.height), Trim);
                float railTop = 0.95f;
                for (float z = Well.yMin + 0.12f; z < Well.yMax - 1.0f; z += 0.16f) well.Box(new Vector3(Well.xMin + 0.04f, railTop / 2, z), new Vector3(0.035f, railTop, 0.035f), Riser);
                for (float x = Well.xMin + 0.12f; x < Well.xMax - 0.05f; x += 0.16f) well.Box(new Vector3(x, railTop / 2, Well.yMin + 0.04f), new Vector3(0.035f, railTop, 0.035f), Riser);
                well.Box(new Vector3(Well.xMin + 0.04f, railTop + 0.03f, (Well.yMin + Well.yMax - 1.0f) / 2), new Vector3(0.07f, 0.06f, Well.height - 1.0f), Tread);
                well.Box(new Vector3(Well.center.x, railTop + 0.03f, Well.yMin + 0.04f), new Vector3(Well.width, 0.06f, 0.07f), Tread);
                well.Box(new Vector3(Well.xMin + 0.04f, 0.6f, Well.yMax - 1.0f), new Vector3(0.2f, 1.2f, 0.2f), Riser);
                well.Sphere(new Vector3(Well.xMin + 0.04f, 1.3f, Well.yMax - 1.0f), 0.09f, Riser, 10);
                Add("Fixtures", fx, toy);
                Add("Staircase", stairs, toy, rooms: 1 << Gallery);
                Add("Stairwell", well, toy, rooms: 1 << Hall);
                // light switches beside the front door: part of the front wall, cut away with it
                var switches = new SidneyPolish.MB();
                foreach (var s in new[] { -1f, 1f }) switches.Box(new Vector3(s * 0.85f, 1.2f, G0 + 0.012f), new Vector3(0.08f, 0.12f, 0.024f), Trim);
                Add("Light switches", switches, toy, wall: true, inward: new Vector3(0, 0, 1));
                // each room on a cream plinth over a soft pastel ground of its own, like House 1's rooms
                var plinth = new SidneyPolish.MB();
                for (int i = 0; i < Rooms.Length; i++)
                    foreach (var c in Slabs(i))
                    {
                        plinth.Box(new Vector3(c.center.x, -0.12f - PlinthH / 2, c.center.y), new Vector3(c.width, PlinthH, c.height), Plinth);
                        plinth.Box(new Vector3(c.center.x, -0.12f - PlinthH + 0.03f, c.center.y), new Vector3(c.width + 0.04f, 0.06f, c.height + 0.04f), Plinth * 0.86f);
                    }
                Add("Plinth", plinth, toy, false);
                for (int i = 0; i < Rooms.Length; i++)
                {
                    var (inner, outer) = Grounds[i];
                    // (the upstairs hall's ground leaves the stairwell open, so the flight shows all the way down)
                    Save("Backdrop " + RoomNames[i], Ground(Cell(Rooms[i]), inner, outer, i == Hall ? Well : (Rect?)null), toy, false, false, default, false, 1 << i);
                }
                return pieces;
            }

            const float PlinthH = 0.34f;
            static readonly Color Plinth = H("#F1E4D2");
            static readonly (Color inner, Color outer)[] Grounds =
            {
                (H("#C9DDBE"), H("#8FAE92")), (H("#C4DDEC"), H("#86A8C2")), (H("#F1E2B6"), H("#C9B27C")), (H("#D9D6D0"), H("#A6A29A")),
                (H("#D6CDEA"), H("#9890C0")), (H("#F2CFD8"), H("#C493A4")), (H("#CDE6DC"), H("#8DB5A6")),
            };

            /// <summary>A room's ground below its plinth: a big disc shading from inner to outer, and a soft shadow at its foot.</summary>
            static Mesh Ground(Rect cell, Color inner, Color outer, Rect? hole = null)
            {
                var v = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
                float y = -0.12f - PlinthH - 0.005f; var c = cell.center;
                float[] radii = { 0, 2.5f, 5, 8, 12, 17, 24, 45 };
                const int seg = 48;
                Color At(float r) => Color.Lerp(inner, outer, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(Mathf.Max(cell.width, cell.height) * 0.4f, 17, r)));
                if (hole.HasValue)
                {
                    // round the hole: small squares out to a circle past it, then the usual rings from there
                    var h = hole.Value; float r0 = 0;
                    foreach (var p in new[] { new Vector2(h.xMin, h.yMin), new Vector2(h.xMax, h.yMin), new Vector2(h.xMin, h.yMax), new Vector2(h.xMax, h.yMax) }) r0 = Mathf.Max(r0, (p - c).magnitude);
                    r0 = Mathf.Ceil(r0 + 0.3f);
                    const float q = 0.2f;
                    for (float x = c.x - r0; x < c.x + r0; x += q)
                        for (float z = c.y - r0; z < c.y + r0; z += q)
                        {
                            var mid = new Vector2(x + q / 2, z + q / 2);
                            if ((mid - c).magnitude > r0 + 0.15f || x + q > h.xMin && x < h.xMax && z + q > h.yMin && z < h.yMax) continue;
                            int o = v.Count; var cc = At((mid - c).magnitude);
                            foreach (var (px, pz) in new[] { (x, z), (x + q, z), (x + q, z + q), (x, z + q) }) { v.Add(new Vector3(px, y, pz)); col.Add(cc); }
                            tri.AddRange(new[] { o, o + 2, o + 1, o, o + 3, o + 2 });
                        }
                    radii = new[] { r0 }.Concat(radii.Where(r => r > r0 + 1f)).ToArray();
                }
                int ring0 = v.Count;
                for (int k = 0; k < radii.Length; k++)
                    for (int s = 0; s < seg; s++)
                    {
                        float a = s * Mathf.PI * 2 / seg;
                        v.Add(new Vector3(c.x + Mathf.Cos(a) * radii[k], y, c.y + Mathf.Sin(a) * radii[k])); col.Add(At(radii[k]));
                    }
                for (int k = 0; k + 1 < radii.Length; k++)
                    for (int s = 0; s < seg; s++)
                    {
                        int a = ring0 + k * seg + s, b = ring0 + k * seg + (s + 1) % seg, a2 = a + seg, b2 = b + seg;
                        tri.AddRange(new[] { a, b, a2, b, b2, a2 });
                    }
                var shade = At(0);
                foreach (var (grow, dark, lift) in new[] { (0.55f, 0.95f, 0.002f), (0.32f, 0.9f, 0.004f), (0.12f, 0.84f, 0.006f) })
                {
                    var cc = shade * dark; cc.a = 1;
                    var full = Rect.MinMaxRect(cell.xMin - grow, cell.yMin - grow, cell.xMax + grow, cell.yMax + grow);
                    var parts = new List<Rect> { full };
                    if (hole.HasValue)
                    {
                        var h = hole.Value;
                        parts = new List<Rect> { Rect.MinMaxRect(full.xMin, full.yMin, h.xMin, full.yMax), Rect.MinMaxRect(h.xMax, full.yMin, full.xMax, full.yMax),
                            Rect.MinMaxRect(h.xMin, full.yMin, h.xMax, h.yMin), Rect.MinMaxRect(h.xMin, h.yMax, h.xMax, full.yMax) }.Where(r => r.width > 0.01f && r.height > 0.01f).ToList();
                    }
                    foreach (var r in parts)
                    {
                        int o = v.Count;
                        foreach (var (x, z) in new[] { (r.xMin, r.yMin), (r.xMax, r.yMin), (r.xMax, r.yMax), (r.xMin, r.yMax) }) { v.Add(new Vector3(x, y + lift, z)); col.Add(cc); }
                        tri.AddRange(new[] { o, o + 2, o + 1, o, o + 3, o + 2 });
                    }
                }
                var m = new Mesh { indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v); m.SetColors(col); m.SetNormals(v.Select(_ => Vector3.up).ToList()); m.SetUVs(0, v.Select(p => new Vector2(p.x, p.z)).ToList());
                m.SetTriangles(tri, 0); m.RecalculateBounds();
                return m;
            }

            /// <summary>One mesh per set of rooms its triangles belong to (TriRooms); a mesh wholly in one room stays whole.</summary>
            static List<(int, Mesh)> SplitByRoom(Mesh m)
            {
                var v = m.vertices; var n = m.normals; var c = m.colors; var uv = m.uv; var t = m.triangles;
                var groups = new Dictionary<int, List<int>>();
                for (int k = 0; k + 2 < t.Length; k += 3)
                {
                    int mask = TriRooms(v[t[k]], v[t[k + 1]], v[t[k + 2]]);
                    if (!groups.TryGetValue(mask, out var list)) groups[mask] = list = new List<int>();
                    list.Add(k);
                }
                var result = new List<(int, Mesh)>();
                if (groups.Count == 1) { result.Add((groups.Keys.First(), m)); return result; }
                foreach (var kv in groups.OrderBy(g => g.Key))
                {
                    var remap = new Dictionary<int, int>();
                    var pv = new List<Vector3>(); var pn = new List<Vector3>(); var pc = new List<Color>(); var pu = new List<Vector2>(); var pt = new List<int>();
                    foreach (int k in kv.Value)
                        for (int j = 0; j < 3; j++)
                        {
                            int i = t[k + j];
                            if (!remap.TryGetValue(i, out int o))
                            {
                                o = pv.Count; remap[i] = o; pv.Add(v[i]);
                                if (n.Length == v.Length) pn.Add(n[i]);
                                if (c.Length == v.Length) pc.Add(c[i]);
                                if (uv.Length == v.Length) pu.Add(uv[i]);
                            }
                            pt.Add(o);
                        }
                    var part = new Mesh { name = m.name, indexFormat = IndexFormat.UInt32 };
                    part.SetVertices(pv); if (pn.Count > 0) part.SetNormals(pn); if (pc.Count > 0) part.SetColors(pc); if (pu.Count > 0) part.SetUVs(0, pu);
                    part.SetTriangles(pt, 0); part.RecalculateBounds();
                    result.Add((kv.Key, part));
                }
                Object.DestroyImmediate(m);
                return result;
            }

            /// <summary>Skirting and crown moulding (broken at doorways and where a partition meets the wall), casings, sills,
            /// sashes and daylight at the windows, the glazed front door, the French doors and the garage door.</summary>
            static void Mouldings(Template.Wall w, int side, float[] junctions, SidneyPolish.MB trim, SidneyPolish.MB day)
            {
                float face = side == 0 ? 0 : w.thick;
                float F(float d) => side == 0 ? -d : w.thick + d;               // d metres out from this face
                var stops = w.gaps.Where(g => g.kind != 1).Select(g => (a: g.s0 - 0.08f, b: g.s1 + 0.08f)).ToList();
                foreach (var j in junctions) stops.Add((j - PT / 2, j + PT / 2));
                var runs = new List<(float a, float b)> { (0, w.len) };
                foreach (var d in stops)
                {
                    var next = new List<(float, float)>();
                    foreach (var r in runs)
                    {
                        if (d.b <= r.a || d.a >= r.b) { next.Add(r); continue; }
                        if (d.a > r.a) next.Add((r.a, d.a));
                        if (d.b < r.b) next.Add((d.b, r.b));
                    }
                    runs = next;
                }
                foreach (var (ra, rb) in runs)
                {
                    w.Box(trim, ra, rb, 0, 0.13f, face, F(0.022f), Trim);                    // skirting
                    w.Box(trim, ra, rb, 0.13f, 0.15f, face, F(0.012f), Trim * 0.97f);
                    w.Box(trim, ra, rb, H - 0.12f, H, face, F(0.06f), Trim);                // crown
                    w.Box(trim, ra, rb, H - 0.16f, H - 0.12f, face, F(0.03f), Trim * 0.97f);
                }
                foreach (var g in w.gaps)
                {
                    float c = 0.08f, sm = (g.s0 + g.s1) / 2, gw = w.thick * 0.55f;
                    if (g.kind == 1)
                    {
                        w.Box(trim, g.s0 - c, g.s0, g.y0, g.y1, face, F(0.03f), Trim);
                        w.Box(trim, g.s1, g.s1 + c, g.y0, g.y1, face, F(0.03f), Trim);
                        w.Box(trim, g.s0 - c - 0.03f, g.s1 + c + 0.03f, g.y1, g.y1 + c + 0.02f, face, F(0.035f), Trim);
                        w.Box(trim, g.s0 - 0.12f, g.s1 + 0.12f, g.y0 - 0.05f, g.y0, F(-w.thick * 0.6f), F(0.07f), Trim);        // deep sill
                        w.Box(trim, g.s0 - 0.05f, g.s1 + 0.05f, g.y0 - 0.16f, g.y0 - 0.05f, face, F(0.02f), Trim);           // apron
                        w.Box(trim, g.s0, g.s1, g.y0, g.y0 + 0.05f, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, g.s0, g.s1, g.y1 - 0.05f, g.y1, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, g.s0, g.s0 + 0.05f, g.y0, g.y1, gw - 0.02f, gw + 0.02f, Trim);
                        w.Box(trim, g.s1 - 0.05f, g.s1, g.y0, g.y1, gw - 0.02f, gw + 0.02f, Trim);
                        // sashes: one per 0.85 m of width (k.png's double, b.png's triple), each two panes across, three up
                        int sashes = Mathf.Max(1, Mathf.RoundToInt((g.s1 - g.s0) / 0.85f));
                        for (int k = 1; k < sashes; k++) { float s = g.s0 + k * (g.s1 - g.s0) / sashes; w.Box(trim, s - 0.03f, s + 0.03f, g.y0, g.y1, gw - 0.025f, gw + 0.025f, Trim); }
                        for (int k = 0; k < sashes; k++) { float s = g.s0 + (k + 0.5f) * (g.s1 - g.s0) / sashes; w.Box(trim, s - 0.015f, s + 0.015f, g.y0, g.y1, gw - 0.02f, gw + 0.02f, Trim); }
                        foreach (var f in new[] { 1 / 3f, 2 / 3f }) { float y = g.y0 + f * (g.y1 - g.y0); w.Box(trim, g.s0, g.s1, y - 0.015f, y + 0.015f, gw - 0.02f, gw + 0.02f, Trim); }
                        w.Box(day, g.s0, g.s1, g.y0, g.y1, w.thick - 0.02f, w.thick - 0.01f, Color.white);
                        continue;
                    }
                    // doors: casing on this face, linings across the reveals
                    w.Box(trim, g.s0 - c, g.s0, 0, g.y1 + c, face, F(0.03f), Trim);
                    w.Box(trim, g.s1, g.s1 + c, 0, g.y1 + c, face, F(0.03f), Trim);
                    w.Box(trim, g.s0 - c, g.s1 + c, g.y1, g.y1 + c, face, F(0.03f), Trim);
                    if (side == 0)
                    {
                        w.Box(trim, g.s0, g.s0 + 0.02f, 0, g.y1, 0, w.thick, Trim);
                        w.Box(trim, g.s1 - 0.02f, g.s1, 0, g.y1, 0, w.thick, Trim);
                        w.Box(trim, g.s0, g.s1, g.y1 - 0.02f, g.y1, 0, w.thick, Trim);
                        w.Box(trim, g.s0, g.s1, 0, 0.015f, 0, w.thick, FloorLine);           // threshold
                    }
                    float dm = w.thick / 2;
                    if (g.kind == 0 && side == 0)
                    {   // the front door from inside: wood, a glazed top light over two panels, brass handle
                        w.Box(trim, g.s0 + 0.02f, g.s1 - 0.02f, 0.015f, g.y1 - 0.02f, dm - 0.025f, dm + 0.025f, Door);
                        float gy0 = 1.2f, gy1 = 2.0f, gs0 = g.s0 + 0.2f, gs1 = g.s1 - 0.2f;
                        w.Box(day, gs0, gs1, gy0, gy1, dm - 0.032f, dm - 0.027f, Color.white);
                        w.Box(trim, sm - 0.02f, sm + 0.02f, gy0, gy1, dm - 0.04f, dm - 0.03f, DoorDark);
                        w.Box(trim, gs0, gs1, (gy0 + gy1) / 2 - 0.02f, (gy0 + gy1) / 2 + 0.02f, dm - 0.04f, dm - 0.03f, DoorDark);
                        foreach (var y in new[] { 0.2f, 0.62f }) foreach (var s in new[] { sm - 0.27f, sm + 0.04f }) w.Box(trim, s, s + 0.23f, y, y + 0.36f, dm - 0.04f, dm - 0.025f, Door * 1.1f);
                        w.Box(trim, g.s1 - 0.17f, g.s1 - 0.13f, 0.95f, 1.15f, dm - 0.06f, dm - 0.025f, Brass);
                        trim.Sphere(w.P(g.s1 - 0.15f, 1.0f, dm - 0.075f), 0.035f, Brass, 8);
                    }
                    if (g.kind == 3 && side == 0)
                    {   // the French doors (rear.png): two glazed leaves, eight panes each, brass handles; they stay shut
                        foreach (var (a, b) in new[] { (g.s0 + 0.02f, sm - 0.01f), (sm + 0.01f, g.s1 - 0.02f) })
                        {
                            w.Box(trim, a, b, 0.015f, g.y1 - 0.02f, dm - 0.03f, dm + 0.03f, Trim);
                            w.Box(day, a + 0.07f, b - 0.07f, 0.12f, g.y1 - 0.1f, dm - 0.036f, dm - 0.031f, Color.white);
                            float mid = (a + b) / 2; w.Box(trim, mid - 0.015f, mid + 0.015f, 0.12f, g.y1 - 0.1f, dm - 0.045f, dm - 0.035f, Trim);
                            for (int k = 1; k < 4; k++) { float y = 0.12f + k * (g.y1 - 0.22f) / 4; w.Box(trim, a + 0.07f, b - 0.07f, y - 0.015f, y + 0.015f, dm - 0.045f, dm - 0.035f, Trim); }
                        }
                        foreach (var s in new[] { sm - 0.07f, sm + 0.05f }) w.Box(trim, s, s + 0.02f, 0.92f, 1.18f, dm - 0.07f, dm - 0.03f, Brass);
                    }
                    if (g.kind == 5 && side == 0)
                    {   // the garage door from inside (garage.png): slate-teal panels in three rows, a row of lites along the top
                        w.Box(trim, g.s0 + 0.02f, g.s1 - 0.02f, 0.015f, g.y1 - 0.02f, dm - 0.03f, dm + 0.03f, Teal);
                        for (int row = 0; row < 3; row++)
                            foreach (var (a, b) in new[] { (g.s0 + 0.12f, sm - 0.06f), (sm + 0.06f, g.s1 - 0.12f) })
                                w.Box(trim, a, b, 0.12f + row * 0.55f, 0.55f + row * 0.55f, dm - 0.04f, dm - 0.03f, Teal * 1.08f);
                        for (int k = 0; k < 4; k++)
                        {
                            float s = g.s0 + (k + 0.5f) * (g.s1 - g.s0) / 4;
                            w.Box(day, s - 0.26f, s + 0.26f, 1.8f, 2.12f, dm - 0.036f, dm - 0.031f, Color.white);
                            w.Box(trim, s - 0.015f, s + 0.015f, 1.8f, 2.12f, dm - 0.045f, dm - 0.035f, Teal * 0.9f);
                        }
                        foreach (var s in new[] { g.s0 + 0.1f, g.s1 - 0.1f })
                            for (int k = 0; k < 4; k++) w.Box(trim, s - 0.03f, s + 0.03f, 0.3f + k * 0.55f, 0.36f + k * 0.55f, dm - 0.05f, dm - 0.03f, Iron);
                    }
                }
            }
        }
    }
}
