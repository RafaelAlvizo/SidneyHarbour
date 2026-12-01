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
    /// <summary>Surgical visual-geometry repairs for the five screenshot defects: leftover roof
    /// shards between kit buildings, disconnected Ground stairs, a local cove/seawall overlay,
    /// shoreline seams, and the marina approach slope. Does not rebuild the town or move buildings.</summary>
    public static class SidneyGeometryFix
    {
        const string Scene = "Assets/Sidney/Scenes/Sidney.unity";
        const string OutDir = "Assets/Sidney/Town/Generated/GeometryFix";
        const string Reports = "Reports/Sidney/GeometryFix";
        public static readonly List<string> Log = new List<string>();
        static Transform town;
        static float sea;
        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));

        [MenuItem("Sidney Harbor/Repair screenshot geometry")]
        public static void Apply()
        {
            Log.Clear();
            Directory.CreateDirectory(OutDir);
            Directory.CreateDirectory(Reports);
            var scene = EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            town = GameObject.Find("Sidney (town)")?.transform;
            if (!town) throw new InvalidOperationException("SidneyGeometryFix needs the saved Sidney scene.");
            var layout = SidneyTownBuilder.LoadLayout();
            sea = layout.F("seaY", -1.7f);
            Physics.SyncTransforms();
            var before = BeaconSignature();
            RestoreOverbroadEdits();
            DiagnoseBuildings();
            RepairRoofShards();
            RepairKitRoofSpikes();
            RepairMarinaApproach();
            RepairMarinaOverwaterSheet();
            RepairDisconnectedStairs();
            RepairShorelineSeams();
            Physics.SyncTransforms();
            var after = BeaconSignature();
            if (!before.SequenceEqual(after))
                throw new InvalidOperationException("Beacon building transforms changed; scene has not been saved.");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            File.WriteAllLines(Reports + "/repair.txt", Log);
            CaptureShots();
            foreach (var l in Log) Debug.Log("SIDNEY_GEOM " + l);
        }

        static bool SkipAsset(MeshFilter mf, bool allowPolishRoofs = false)
        {
            string path = mf.sharedMesh ? AssetDatabase.GetAssetPath(mf.sharedMesh) : "";
            if (path.IndexOf("HousingGates", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (path.IndexOf("Roundabout", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (mf.name.IndexOf("Roundabout", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (mf.name.IndexOf("HousingGate", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (allowPolishRoofs) return false;
            if (path.IndexOf("/Polish/", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (path.IndexOf("Storefront", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>Undo the previous pass's Ground triangle deletions and false-positive pier stair
        /// snaps. Roof-shard Cut edits, marina vertex snaps, and the shoreline overlay are kept.</summary>
        static void RestoreOverbroadEdits()
        {
            var waterfront = town.Find("Repaired waterfront slopes v1");
            if (waterfront)
            {
                Object.DestroyImmediate(waterfront.gameObject);
                Log.Add("restore: removed Repaired waterfront slopes v1 (Ground triangle deletions punched marina holes)");
            }
            var stairs = town.Find("Repaired stairs v1");
            if (stairs)
            {
                Object.DestroyImmediate(stairs.gameObject);
                Log.Add("restore: removed Repaired stairs v1 marker so a tighter pass can run");
            }
            var cove = town.Find("Repaired cove cutoff v1");
            var coveMesh = town.Find("Ground cove cutoff apron");
            if (coveMesh)
            {
                Object.DestroyImmediate(coveMesh.gameObject);
                Log.Add("restore: removed cove overlay apron (it extended a beige sheet over the water)");
            }
            if (cove) Object.DestroyImmediate(cove.gameObject);
            var coveAsset = OutDir + "/CoveCutoffApron.asset";
            if (AssetDatabase.LoadAssetAtPath<Object>(coveAsset)) AssetDatabase.DeleteAsset(coveAsset);
            int restored = 0;
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true))
            {
                var src = mf.sharedMesh; if (!src) continue;
                string path = AssetDatabase.GetAssetPath(src);
                if (path.IndexOf("/GeometryFix/", StringComparison.Ordinal) < 0) continue;
                if (src.name.IndexOf("nowaterdiag", StringComparison.OrdinalIgnoreCase) < 0 &&
                    mf.name.IndexOf("nowaterdiag", StringComparison.OrdinalIgnoreCase) < 0 &&
                    path.IndexOf("nowaterdiag", StringComparison.OrdinalIgnoreCase) < 0) continue;
                var original = OriginalChunkMesh(mf.name);
                if (!original)
                {
                    Log.Add("restore: no original mesh for " + mf.name + " (was " + src.name + ")");
                    continue;
                }
                foreach (var mc in mf.GetComponents<MeshCollider>())
                    if (mc.sharedMesh == src || mc.sharedMesh == original) { mc.sharedMesh = null; mc.sharedMesh = original; }
                mf.sharedMesh = original;
                restored++;
                Log.Add("restore: " + mf.name + " <- " + AssetDatabase.GetAssetPath(original));
            }
            foreach (var leftover in new[]
            {
                "Ground_0_1_nowaterdiag.asset", "Ground_1_1_nowaterdiag.asset", "Ground_-1_2_nowaterdiag.asset",
                "RepairedSeawalls.asset", "RepairedBeachApron.asset", "M_RepairedSeawall.mat"
            })
            {
                string p = OutDir + "/" + leftover;
                if (AssetDatabase.LoadAssetAtPath<Object>(p)) AssetDatabase.DeleteAsset(p);
            }
            Log.Add("restore: retargeted " + restored + " MeshFilters off GeometryFix nowaterdiag copies");
        }

        static Mesh OriginalChunkMesh(string filterName)
        {
            var repaired = AssetDatabase.LoadAssetAtPath<Mesh>(SidneyMeshRepair.Folder + "/Town/" + filterName + ".asset");
            if (repaired) return repaired;
            int under = filterName.IndexOf('_');
            if (under < 0) return null;
            string chunk = filterName.Substring(under + 1);
            string fbx = "Assets/Sidney/Town/Sidney_" + chunk + ".fbx";
            return AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Mesh>().FirstOrDefault(m => m.name == filterName);
        }

        static void DiagnoseBuildings()
        {
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.name.StartsWith("Buildings", StringComparison.Ordinal)) continue;
                var src = mf.sharedMesh;
                string path = src ? AssetDatabase.GetAssetPath(src) : "";
                Log.Add("buildings mf=" + mf.name + " mesh=" + (src ? src.name : "null") + " readable=" +
                    (src && src.isReadable) + " verts=" + (src ? src.vertexCount : 0) + " skip=" + SkipAsset(mf) + " path=" + path);
            }
        }

        static void CaptureShots()
        {
            var cam = Camera.main ? Camera.main : Object.FindAnyObjectByType<Camera>();
            if (!cam) { Log.Add("shots: no camera"); return; }
            try
            {
                cam.nearClipPlane = 0.2f;
                Directory.CreateDirectory(Reports + "/shots");
                var shots = new (string id, Vector3 pos, Vector3 look, float fov)[]
                {
                    ("01-market-gable", new Vector3(-72.0f, 1.55f, -7.5f), new Vector3(-73.0f, 18.0f, -24.0f), 50),
                    ("02-market-up", new Vector3(-70.0f, 1.8f, -10.0f), new Vector3(-72.5f, 22.0f, -23.5f), 48),
                    ("01b-market-street", new Vector3(-60.0f, 1.5f, -6.0f), new Vector3(-74.0f, 10.0f, -22.0f), 58),
                    ("03-marina-approach", new Vector3(-12.5f, 1.55f, 149.5f), new Vector3(-3.5f, -0.15f, 160.5f), 60),
                    ("04-shore-south", new Vector3(-18f, 2.2f, -70f), new Vector3(-2f, 0.2f, -95f), 58),
                    ("05-promenade", new Vector3(-22f, 1.85f, -6f), new Vector3(-6f, 0.35f, -36f), 58),
                    ("06-beach-cutoff", new Vector3(-20f, 2.0f, -36f), new Vector3(4f, 0.1f, -68f), 55),
                    ("07-user-white", new Vector3(-5.5f, 1.55f, 146.5f), new Vector3(6.0f, -0.4f, 158.0f), 58),
                    ("08-stairs-wall", new Vector3(-16f, 1.4f, 8f), new Vector3(-12f, 0.4f, -6f), 50),
                };
                foreach (var s in shots)
                {
                    SidneyPipelineTest.Shot(cam, s.pos, s.look, "GeometryFix/shots/" + s.id + ".png", s.fov, 1280, 720);
                    Log.Add("shot " + s.id);
                }
            }
            catch (Exception e) { Log.Add("shots: " + e.GetType().Name + " " + e.Message); }
        }

        static string[] BeaconSignature() => new[] { "Storybook buildings", "Cozy buildings" }
            .Select(GameObject.Find).Where(g => g)
            .SelectMany(g => g.transform.Cast<Transform>())
            .Where(t => Mathf.Abs(t.position.z) < 55)
            .Select(t => t.parent.name + "/" + t.name + " " + t.position.ToString("F4") + " " +
                t.rotation.ToString("F4") + " " + t.localScale.ToString("F4"))
            .OrderBy(s => s, StringComparer.Ordinal).ToArray();

        static bool RoofMat(Material m) => m && m.name.IndexOf("Roof", StringComparison.OrdinalIgnoreCase) >= 0;

        static Bounds WorldBounds(Transform t)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToArray();
            if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs.Skip(1)) b.Encapsulate(r.bounds);
            return b;
        }

        static List<Bounds> OccupiedRendererSolids()
        {
            var list = new List<Bounds>();
            foreach (var parentName in new[] { "Storybook buildings", "Cozy buildings" })
            {
                var p = GameObject.Find(parentName)?.transform; if (!p) continue;
                foreach (Transform b in p) if (b.gameObject.activeSelf) list.Add(WorldBounds(b));
            }
            foreach (var c in town.GetComponentsInChildren<BoxCollider>(true))
                if (c.name.StartsWith("Collider solid") && c.size.y >= 2.5f) list.Add(c.bounds);
            return list;
        }

        static List<Bounds> OccupiedSolids()
        {
            var list = new List<Bounds>();
            foreach (var parentName in new[] { "Storybook buildings", "Cozy buildings" })
            {
                var p = GameObject.Find(parentName)?.transform; if (!p) continue;
                foreach (Transform b in p)
                {
                    if (!b.gameObject.activeSelf) continue;
                    var boxes = b.GetComponentsInChildren<BoxCollider>(true)
                        .Where(c => c.enabled && c.size.y >= 2f).ToArray();
                    if (boxes.Length > 0)
                    {
                        var bb = boxes[0].bounds;
                        for (int i = 1; i < boxes.Length; i++) bb.Encapsulate(boxes[i].bounds);
                        list.Add(bb);
                    }
                    else list.Add(WorldBounds(b));
                }
            }
            foreach (var c in town.GetComponentsInChildren<BoxCollider>(true))
                if (c.name.StartsWith("Collider solid") && c.size.y >= 2.5f) list.Add(c.bounds);
            return list;
        }

        static bool Inside(List<Bounds> boxes, Vector3 p, Vector3 pad)
        {
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i];
                if (p.x >= b.min.x - pad.x && p.x <= b.max.x + pad.x &&
                    p.y >= b.min.y - pad.y && p.y <= b.max.y + pad.y &&
                    p.z >= b.min.z - pad.z && p.z <= b.max.z + pad.z) return true;
            }
            return false;
        }

        static float HostRoofTop(List<Bounds> boxes, Vector3 p)
        {
            float top = float.NaN;
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i];
                if (p.x < b.min.x - 0.4f || p.x > b.max.x + 0.4f || p.z < b.min.z - 0.4f || p.z > b.max.z + 0.4f) continue;
                if (float.IsNaN(top) || b.max.y > top) top = b.max.y;
            }
            return top;
        }

        static string San(string s) => new string(s.Select(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_').ToArray());

        static void PreferCutMesh(MeshFilter mf)
        {
            if (!mf.name.StartsWith("Buildings_", StringComparison.Ordinal)) return;
            var cur = mf.sharedMesh;
            string curPath = cur ? AssetDatabase.GetAssetPath(cur) : "";
            // Storefront polish lives on these MeshFilters; never replace that mesh with the older Cut copy.
            if (curPath.IndexOf("/Polish/", StringComparison.Ordinal) >= 0) return;
            if (curPath.IndexOf("Storefront", StringComparison.OrdinalIgnoreCase) >= 0) return;
            var cut = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Sidney/Town/Generated/Cut/" + mf.name + "_cut.asset");
            if (!cut) return;
            if (cur == cut || curPath.IndexOf("/Cut/", StringComparison.Ordinal) >= 0) return;
            foreach (var mc in mf.GetComponents<MeshCollider>())
                if (mc.sharedMesh == cur || mc.sharedMesh == cut) { mc.sharedMesh = null; mc.sharedMesh = cut; }
            mf.sharedMesh = cut;
            Log.Add("roof shards: assigned Cut mesh to " + mf.name);
        }

        static Mesh Commit(MeshFilter mf, Mesh src, List<List<int>> subs, string suffix)
        {
            string path = AssetDatabase.GetAssetPath(src);
            var dst = path.StartsWith("Assets/Sidney/Town/Generated/", StringComparison.Ordinal) ? src : Object.Instantiate(src);
            for (int s = 0; s < subs.Count; s++) dst.SetTriangles(subs[s], s);
            dst.RecalculateBounds();
            if (dst != src)
            {
                dst.name = src.name + suffix;
                string to = OutDir + "/" + San(mf.name) + suffix + ".asset";
                if (AssetDatabase.LoadAssetAtPath<Mesh>(to)) AssetDatabase.DeleteAsset(to);
                AssetDatabase.CreateAsset(dst, to);
            }
            else EditorUtility.SetDirty(dst);
            foreach (var mc in mf.GetComponents<MeshCollider>())
                if (mc.sharedMesh == src || mc.sharedMesh == dst) { mc.sharedMesh = null; mc.sharedMesh = dst; }
            mf.sharedMesh = dst;
            return dst;
        }

        /// <summary>Issue 1: leftover M_Roof* triangles from cut Buildings_ chunks that still fill the
        /// alley between kit buildings (Fresh Market / apartment gable, and the same class downtown).</summary>
        static void RepairRoofShards()
        {
            var marker = town.Find("Repaired roof shards v1");
            if (marker) Object.DestroyImmediate(marker.gameObject);
            var solids = OccupiedSolids();
            var keepSolids = OccupiedRendererSolids();
            var padKeep = new Vector3(0.25f, 1.2f, 0.25f);
            var padAlley = new Vector3(-0.45f, 0.15f, -0.45f);
            int meshes = 0, dropped = 0;
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf.name.StartsWith("Buildings_", StringComparison.Ordinal) || SkipAsset(mf, allowPolishRoofs: true)) continue;
                PreferCutMesh(mf);
                var mr = mf.GetComponent<MeshRenderer>(); var src = mf.sharedMesh;
                if (!mr || !SidneyMeshRepair.CanRead(src))
                {
                    Log.Add("roof shards: skipped " + mf.name + " readable=" + (src && src.isReadable));
                    continue;
                }
                var mats = mr.sharedMaterials; var v = src.vertices; var w = mf.transform.localToWorldMatrix;
                var subs = new List<List<int>>(); int removed = 0, roofCount = 0;
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    var tri = src.GetTriangles(s); var keep = new List<int>(tri.Length);
                    bool roof = s < mats.Length && RoofMat(mats[s]);
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        var a = w.MultiplyPoint3x4(v[tri[t]]); var b = w.MultiplyPoint3x4(v[tri[t + 1]]); var c = w.MultiplyPoint3x4(v[tri[t + 2]]);
                        var mid = (a + b + c) / 3f;
                        float hiY = Mathf.Max(a.y, b.y, c.y);
                        float spanY = hiY - Mathf.Min(a.y, b.y, c.y);
                        float e1 = Vector3.Distance(a, b), e2 = Vector3.Distance(b, c), e3 = Vector3.Distance(c, a);
                        float longest = Mathf.Max(e1, Mathf.Max(e2, e3));
                        float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                        bool alley = mid.x > -88f && mid.x < -58f && mid.z > -38f && mid.z < -6f;
                        float hostTop = HostRoofTop(solids, mid);
                        // Renderer bounds of the curved apartment swallow the alley and even include the
                        // leftover spike, so Inside() used to keep the triangles we need to delete.
                        // Collider footprints do not. Giant / floating RoofTile faces in this gap are
                        // lot-clip leftovers (M_RoofTile #DE7D63), not the market gable.
                        bool aboveHost = roof && alley && !float.IsNaN(hostTop) && hiY > hostTop + 2.5f;
                        bool skyNeedle = roof && alley && (hiY > 16f || mid.y > 14.5f);
                        bool giant = roof && alley && (longest > 8f || area > 6f);
                        if (roof) roofCount++;
                        bool shard = roof && !Inside(keepSolids, mid, padKeep) && mid.y > 2.2f && (spanY > 3.2f || longest > 7.5f || area > 8f);
                        bool market = roof && alley && mid.y > 3.2f && (spanY > 2.0f || longest > 5.0f || area > 4f)
                            && !Inside(solids, mid, padAlley);
                        if (shard || market || aboveHost || skyNeedle || giant)
                        {
                            if (removed < 12) Log.Add("roof drop " + mf.name + " mid=" + mid.ToString("F1") + " hiY=" + hiY.ToString("F1")
                                + " spanY=" + spanY.ToString("F1") + " L=" + longest.ToString("F1") + " area=" + area.ToString("F1")
                                + " roof=" + roof + " inside=" + Inside(solids, mid, padAlley) + " giant=" + giant + " needle=" + skyNeedle);
                            removed++; continue;
                        }
                        keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]);
                    }
                    subs.Add(keep);
                }
                Log.Add("roof shards: " + mf.name + " roofTris=" + roofCount + " drop=" + removed);
                if (removed == 0) continue;
                Commit(mf, src, subs, "_noshard");
                meshes++; dropped += removed;
            }
            new GameObject("Repaired roof shards v1").transform.SetParent(town, false);
            Log.Add("roof shards: dropped " + dropped + " leftover roof triangles in " + meshes + " Buildings_ meshes");
        }

        /// <summary>Log the market-gap kit footprints and drop M_RoofTile sky-spike triangles that
        /// live on kit meshes (the apartment uses M_RoofFlat; terracotta leftover should not be there).
        /// Does not rewrite shared kit FBX: Commit clones non-Generated meshes.</summary>
        static void RepairKitRoofSpikes()
        {
            if (town.Find("Repaired kit roof spikes v1")) { Log.Add("kit roofs: already applied"); return; }
            foreach (var parentName in new[] { "Storybook buildings", "Cozy buildings" })
            {
                var p = GameObject.Find(parentName)?.transform; if (!p) continue;
                foreach (Transform b in p)
                {
                    if (Mathf.Abs(b.position.x + 70f) > 45f || Mathf.Abs(b.position.z + 18f) > 40f) continue;
                    var rb = WorldBounds(b);
                    var box = b.GetComponentsInChildren<BoxCollider>(true).FirstOrDefault(c => c.enabled && c.size.y >= 2f);
                    Log.Add("kit near market " + b.name + " pos=" + b.position.ToString("F1")
                        + " rend=" + rb.min.ToString("F1") + ".." + rb.max.ToString("F1")
                        + (box ? " box=" + box.bounds.min.ToString("F1") + ".." + box.bounds.max.ToString("F1") : " box=none"));
                }
            }
            int meshes = 0, dropped = 0;
            foreach (var parentName in new[] { "Storybook buildings", "Cozy buildings" })
            {
                var p = GameObject.Find(parentName)?.transform; if (!p) continue;
                foreach (Transform b in p)
                {
                    if (!b.gameObject.activeSelf) continue;
                    if (Mathf.Abs(b.position.x + 65f) > 25f || Mathf.Abs(b.position.z + 13f) > 25f) continue;
                    var box = b.GetComponentsInChildren<BoxCollider>(true).FirstOrDefault(c => c.enabled && c.size.y >= 2f);
                    float cut = box ? box.bounds.max.y + 4f : b.position.y + 24f;
                    foreach (var mf in b.GetComponentsInChildren<MeshFilter>(true))
                    {
                        var mr = mf.GetComponent<MeshRenderer>(); var src = mf.sharedMesh;
                        if (!mr || !SidneyMeshRepair.CanRead(src)) continue;
                        var mats = mr.sharedMaterials; var v = src.vertices; var w = mf.transform.localToWorldMatrix;
                        var subs = new List<List<int>>(); int removed = 0;
                        for (int s = 0; s < src.subMeshCount; s++)
                        {
                            var tri = src.GetTriangles(s); var keep = new List<int>(tri.Length);
                            string matName = s < mats.Length && mats[s] ? mats[s].name : "";
                            bool tile = matName.IndexOf("RoofTile", StringComparison.OrdinalIgnoreCase) >= 0;
                            bool roof = RoofMat(s < mats.Length ? mats[s] : null);
                            for (int t = 0; t < tri.Length; t += 3)
                            {
                                var a = w.MultiplyPoint3x4(v[tri[t]]); var b3 = w.MultiplyPoint3x4(v[tri[t + 1]]); var c = w.MultiplyPoint3x4(v[tri[t + 2]]);
                                float hiY = Mathf.Max(a.y, b3.y, c.y);
                                float e1 = Vector3.Distance(a, b3), e2 = Vector3.Distance(b3, c), e3 = Vector3.Distance(c, a);
                                float longest = Mathf.Max(e1, Mathf.Max(e2, e3));
                                if (tile || (roof && (hiY > 28f || longest > 14f)))
                                {
                                    if (removed < 8) Log.Add("kit spike " + b.name + "/" + mf.name + " mat=" + matName
                                        + " hiY=" + hiY.ToString("F1") + " L=" + longest.ToString("F1") + " cut=" + cut.ToString("F1"));
                                    removed++; continue;
                                }
                                keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]);
                            }
                            subs.Add(keep);
                        }
                        if (removed == 0) continue;
                        Commit(mf, src, subs, "_kitnoshard");
                        meshes++; dropped += removed;
                        Log.Add("kit roofs: " + removed + " spike triangles out of " + b.name + "/" + mf.name);
                    }
                }
            }
            new GameObject("Repaired kit roof spikes v1").transform.SetParent(town, false);
            Log.Add("kit roofs: dropped " + dropped + " spike triangles in " + meshes + " kit meshes");
        }

        struct Edge { public Vector3 a, b, high; }

        /// <summary>Issue 5 leftover: only the handful of giant land-to-sea faces in the marina
        /// approach box. Meshes that match more than a few faces are left unchanged (that was the
        /// previous over-deletion of Ground_0_1 beach).</summary>
        static void RepairMarinaOverwaterSheet()
        {
            if (town.Find("Repaired marina sheet v1")) { Log.Add("marina sheet: already applied"); return; }
            if (SidneySeaAreas.InSea(SidneySeaAreas.Load(SidneyTownBuilder.LoadLayout()), new Vector3(-7.5f, 0f, 160f))) { Log.Add("marina sheet: skipped, the marina is open water (sidney_layout.json \"sea\")"); return; }
            var wallVerts = new List<Vector3>(); var wallIdx = new List<int>();
            var beachVerts = new List<Vector3>(); var beachIdx = new List<int>();
            int dropped = 0, meshes = 0;
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!(mf.name.StartsWith("Ground_") || mf.name.StartsWith("Details_")) || SkipAsset(mf)) continue;
                if (mf.name.Contains("WhiteBoundaries") || mf.name.Contains("coastal") || mf.name.Contains("shingle") ||
                    mf.name.Contains("marina") || mf.name.Contains("upper shingle") || mf.name.Contains("Roundabout")) continue;
                var src = mf.sharedMesh; if (!SidneyMeshRepair.CanRead(src)) continue;
                var v = src.vertices; var w = mf.transform.localToWorldMatrix;
                var subs = new List<List<int>>(); int removed = 0;
                var landEdges = new List<Edge>();
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    var tri = src.GetTriangles(s); var keep = new List<int>(tri.Length);
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        var p = new[] { w.MultiplyPoint3x4(v[tri[t]]), w.MultiplyPoint3x4(v[tri[t + 1]]), w.MultiplyPoint3x4(v[tri[t + 2]]) };
                        int hi = 0, lo = 0;
                        for (int i = 1; i < 3; i++) { if (p[i].y > p[hi].y) hi = i; if (p[i].y < p[lo].y) lo = i; }
                        var mid = (p[0] + p[1] + p[2]) / 3f;
                        float spanY = p[hi].y - p[lo].y;
                        float xz = Vector2.Distance(new Vector2(p[hi].x, p[hi].z), new Vector2(p[lo].x, p[lo].z));
                        float area = Vector3.Cross(p[1] - p[0], p[2] - p[0]).magnitude * 0.5f;
                        bool inBox = mid.z > 152f && mid.z < 168f && mid.x > -16f && mid.x < 8f;
                        bool diagonal = inBox && p[hi].y > 0.05f && p[lo].y < sea + 0.4f && spanY > 1.3f && xz > 5f && area > 10f;
                        if (!diagonal) { keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]); continue; }
                        removed++;
                        var high = new List<Vector3>();
                        foreach (var q in p) if (q.y >= (p[hi].y + p[lo].y) * 0.5f) high.Add(q);
                        if (high.Count >= 2) landEdges.Add(new Edge { a = high[0], b = high[1], high = high[0] });
                    }
                    subs.Add(keep);
                }
                if (removed == 0) continue;
                if (removed > 12)
                {
                    Log.Add("marina sheet: skipped " + mf.name + " (" + removed + " matches, safety cap)");
                    continue;
                }
                Commit(mf, src, subs, "_nosheet");
                meshes++; dropped += removed;
                foreach (var e in landEdges) EmitWallAndBeach(e, wallVerts, wallIdx, beachVerts, beachIdx);
                Log.Add("marina sheet: " + removed + " giant faces out of " + mf.name);
            }
            if (wallIdx.Count > 0)
            {
                var wall = MakeMesh("RepairedMarinaSheetWall", wallVerts, wallIdx);
                var root = new GameObject("Repaired marina sheet v1"); root.transform.SetParent(town, false);
                var wallGo = new GameObject("Ground marina sheet wall"); wallGo.transform.SetParent(root.transform, false);
                wallGo.AddComponent<MeshFilter>().sharedMesh = wall;
                var wallMat = MaterialFrom("M_Pavers", new Color(0.78f, 0.76f, 0.70f, 1f), "M_RepairedMarinaSheet");
                wallGo.AddComponent<MeshRenderer>().sharedMaterial = wallMat;
                wallGo.AddComponent<MeshCollider>().sharedMesh = wall;
                if (beachIdx.Count > 0)
                {
                    var beach = MakeMesh("RepairedMarinaSheetBeach", beachVerts, beachIdx);
                    var beachGo = new GameObject("Ground marina sheet beach"); beachGo.transform.SetParent(root.transform, false);
                    beachGo.AddComponent<MeshFilter>().sharedMesh = beach;
                    var shingle = AssetDatabase.LoadAssetAtPath<Material>(SidneyTownEnvironment.Folder + "/M_CoastalShingle.mat");
                    beachGo.AddComponent<MeshRenderer>().sharedMaterial = shingle ? shingle : wallMat;
                    beachGo.AddComponent<MeshCollider>().sharedMesh = beach;
                }
            }
            else new GameObject("Repaired marina sheet v1").transform.SetParent(town, false);
            Log.Add("marina sheet: dropped " + dropped + " faces in " + meshes + " meshes");
        }

        static void EmitWallAndBeach(Edge e, List<Vector3> wallVerts, List<int> wallIdx, List<Vector3> beachVerts, List<int> beachIdx)
        {
            var along = e.b - e.a; along.y = 0;
            if (along.sqrMagnitude < 1e-6f) along = Vector3.forward * 0.5f;
            var outward = Vector3.Cross(Vector3.up, along.normalized);
            if (Vector3.Dot(outward, Vector3.right) < 0) outward = -outward;
            float top = Mathf.Max(e.a.y, e.b.y, 0.12f);
            float foot = sea + 0.04f;
            var a0 = new Vector3(e.a.x, top, e.a.z);
            var b0 = new Vector3(e.b.x, top, e.b.z);
            var a1 = new Vector3(e.a.x, foot, e.a.z);
            var b1 = new Vector3(e.b.x, foot, e.b.z);
            Quad(wallVerts, wallIdx, a0, b0, b1, a1, true);
            var a2 = a1 + outward * 1.8f; a2.y = sea - 0.12f;
            var b2 = b1 + outward * 1.8f; b2.y = sea - 0.12f;
            Quad(beachVerts, beachIdx, a1, b1, b2, a2, false);
        }

        static void Quad(List<Vector3> v, List<int> idx, Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool bothSides)
        {
            int k = v.Count; v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            idx.AddRange(new[] { k, k + 1, k + 2, k, k + 2, k + 3 });
            if (bothSides) idx.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 });
        }

        static Mesh MakeMesh(string name, List<Vector3> v, List<int> idx)
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(v); mesh.SetTriangles(idx, 0);
            mesh.SetUVs(0, v.Select(p => new Vector2(p.x * 0.35f, p.z * 0.35f)).ToList());
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string path = OutDir + "/" + name + ".asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        static Material MaterialFrom(string source, Color color, string name)
        {
            string path = OutDir + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                var original = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/" + source + ".mat");
                mat = original ? new Material(original) : new Material(Shader.Find("Sidney/Lit"));
                mat.name = name; AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_CozyColor", color);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Issue 5 at the marina: the approach ramp at (-7.5, 160) was tilted on the wrong axis,
        /// so a 15 m deck face slopes into the water as one white triangle. Snap submerged vertices back
        /// onto the intended ramp plane (promenade y=0.15 down to deck y≈-0.65 along X).</summary>
        static void RepairMarinaApproach()
        {
            if (town.Find("Repaired marina approach v1")) { Log.Add("marina approach: already applied"); return; }
            var centre = new Vector3(-7.5f, -0.55f, 160f);
            if (SidneySeaAreas.InSea(SidneySeaAreas.Load(SidneyTownBuilder.LoadLayout()), centre)) { Log.Add("marina approach: skipped, the marina is open water (sidney_layout.json \"sea\")"); return; }
            int changed = 0;
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!(mf.name.StartsWith("Ground") || mf.name.StartsWith("Details_") || mf.name.Contains("marina")) || SkipAsset(mf)) continue;
                var src = mf.sharedMesh; if (!SidneyMeshRepair.CanRead(src)) continue;
                var v = src.vertices; var w = mf.transform.localToWorldMatrix; var iw = w.inverse;
                bool edited = false; int local = 0;
                for (int i = 0; i < v.Length; i++)
                {
                    var p = w.MultiplyPoint3x4(v[i]);
                    if (Mathf.Abs(p.z - centre.z) > 5.5f || p.x < -18f || p.x > 4f) continue;
                    if (p.y > 0.22f) continue;
                    float t = Mathf.InverseLerp(-15f, 0f, p.x);
                    float want = Mathf.Lerp(0.15f, -0.65f, Mathf.Clamp01(t));
                    if (p.x > 0.4f) want = sea + 0.05f;
                    if (p.y >= want - 0.04f) continue;
                    p.y = want;
                    v[i] = iw.MultiplyPoint3x4(p); edited = true; local++;
                }
                if (!edited) continue;
                string path = AssetDatabase.GetAssetPath(src);
                var dst = path.StartsWith("Assets/Sidney/Town/Generated/", StringComparison.Ordinal) ? src : Object.Instantiate(src);
                dst.vertices = v; dst.RecalculateBounds(); dst.RecalculateNormals();
                if (dst != src)
                {
                    dst.name = src.name + "_marinaramp";
                    string to = OutDir + "/" + San(mf.name) + "_marinaramp.asset";
                    if (AssetDatabase.LoadAssetAtPath<Mesh>(to)) AssetDatabase.DeleteAsset(to);
                    AssetDatabase.CreateAsset(dst, to);
                }
                else EditorUtility.SetDirty(dst);
                foreach (var mc in mf.GetComponents<MeshCollider>())
                    if (mc.sharedMesh == src || mc.sharedMesh == dst) { mc.sharedMesh = null; mc.sharedMesh = dst; }
                mf.sharedMesh = dst;
                changed += local;
                Log.Add("marina approach: snapped " + local + " vertices in " + mf.name);
            }
            new GameObject("Repaired marina approach v1").transform.SetParent(town, false);
            Log.Add("marina approach: " + changed + " vertices raised onto the promenade-to-deck plane");
        }

        struct Tread { public Vector3 min, max, mid; public int mesh; public List<int> verts; }

        /// <summary>Issue 2: three-step stone stairs in Ground_ / leftover Buildings_ meshes that no
        /// longer meet the retaining wall or the cobbles. Translate only flights that are actually
        /// floating above the ground; skip pier Details and kit-building porches.</summary>
        static void RepairDisconnectedStairs()
        {
            int clusters = 0, moved = 0;
            var solids = OccupiedSolids();
            var filters = town.GetComponentsInChildren<MeshFilter>(true)
                .Where(m => (m.name.StartsWith("Ground") || m.name.StartsWith("Buildings_") || m.name.StartsWith("Details_"))
                    && !SkipAsset(m, allowPolishRoofs: true) && SidneyMeshRepair.CanRead(m.sharedMesh)
                    && !SidneyRebuild.InKit(m.transform)).ToArray();
            for (int fi = 0; fi < filters.Length; fi++)
            {
                var mf = filters[fi]; var src = mf.sharedMesh; var v = src.vertices; var w = mf.transform.localToWorldMatrix;
                var treads = new List<Tread>();
                var used = new HashSet<int>();
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    var tri = src.GetTriangles(s);
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        var a = w.MultiplyPoint3x4(v[tri[t]]); var b = w.MultiplyPoint3x4(v[tri[t + 1]]); var c = w.MultiplyPoint3x4(v[tri[t + 2]]);
                        var n = Vector3.Cross(b - a, c - a);
                        if (n.sqrMagnitude < 1e-8f || Mathf.Abs(n.normalized.y) < 0.72f) continue;
                        var mid = (a + b + c) / 3f;
                        if (mid.y < 0.12f || mid.y > 1.6f || mid.z < -50f) continue;
                        float xmin = Mathf.Min(a.x, b.x, c.x), xmax = Mathf.Max(a.x, b.x, c.x);
                        float zmin = Mathf.Min(a.z, b.z, c.z), zmax = Mathf.Max(a.z, b.z, c.z);
                        float wx = xmax - xmin, wz = zmax - zmin;
                        float longA = Mathf.Max(wx, wz), shortA = Mathf.Min(wx, wz);
                        if (longA < 1.3f || longA > 4.2f || shortA < 0.18f || shortA > 1.05f) continue;
                        treads.Add(new Tread
                        {
                            min = new Vector3(xmin, Mathf.Min(a.y, b.y, c.y), zmin),
                            max = new Vector3(xmax, Mathf.Max(a.y, b.y, c.y), zmax),
                            mid = mid, mesh = fi,
                            verts = new List<int> { tri[t], tri[t + 1], tri[t + 2] }
                        });
                    }
                }
                for (int i = 0; i < treads.Count; i++)
                {
                    if (used.Contains(i)) continue;
                    var group = new List<int> { i };
                    for (int j = 0; j < treads.Count; j++)
                    {
                        if (j == i || used.Contains(j)) continue;
                        if (Mathf.Abs(treads[j].mid.x - treads[i].mid.x) < 1.6f && Mathf.Abs(treads[j].mid.z - treads[i].mid.z) < 1.6f
                            && Mathf.Abs(treads[j].mid.y - treads[i].mid.y) > 0.08f && Mathf.Abs(treads[j].mid.y - treads[i].mid.y) < 0.55f)
                            group.Add(j);
                    }
                    group = group.Distinct().OrderBy(g => treads[g].mid.y).ToList();
                    if (group.Count < 2 || group.Count > 4) continue;
                    Log.Add("stairs candidate " + mf.name + " n=" + group.Count + " at " + treads[group[0]].mid.ToString("F2")
                        + " y=" + string.Join("/", group.Select(g => treads[g].mid.y.ToString("F2"))));
                    if (mf.name.StartsWith("Buildings_") && Inside(solids, treads[group[0]].mid, new Vector3(0.45f, 1.2f, 0.45f)))
                        continue;
                    foreach (var g in group) used.Add(g);
                    var verts = new HashSet<int>();
                    foreach (var g in group) foreach (var id in treads[g].verts) verts.Add(id);
                    var world = verts.Select(id => w.MultiplyPoint3x4(v[id])).ToList();
                    var c0 = world.Aggregate(Vector3.zero, (p, q) => p + q) / world.Count;
                    Vector3 wallDir = Vector3.zero; float wallDist = 2.4f; bool wallHit = false;
                    foreach (var dir in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                        foreach (var hit in Physics.RaycastAll(c0 + Vector3.up * 0.2f, dir, 2.4f, GroundMask, QueryTriggerInteraction.Ignore))
                            if (hit.normal.y < 0.45f && hit.distance > 0.28f && hit.distance < wallDist)
                            { wallDist = hit.distance; wallDir = dir; wallHit = true; }
                    var lowest = group.Select(g => treads[g]).OrderBy(t => t.mid.y).First();
                    var front = lowest.mid;
                    if (wallHit) front -= wallDir * 0.55f;
                    float ground = float.NaN;
                    foreach (var h in Physics.RaycastAll(new Vector3(front.x, 4f, front.z), Vector3.down, 8f, GroundMask, QueryTriggerInteraction.Ignore))
                        if (h.normal.y > 0.6f && h.distance > 0.05f && (float.IsNaN(ground) || h.point.y < ground)) ground = h.point.y;
                    if (float.IsNaN(ground) || lowest.min.y <= ground + 0.10f)
                    {
                        Log.Add("stairs: not floating at " + c0.ToString("F2") + " ground=" + (float.IsNaN(ground) ? "nan" : ground.ToString("F3")));
                        continue;
                    }
                    var shift = Vector3.zero;
                    if (wallHit && wallDist > 0.08f && wallDist < 1.2f) shift += wallDir * (wallDist - 0.03f);
                    float dy = ground + 0.02f - lowest.min.y;
                    if (dy > -0.7f && dy < -0.04f) shift.y += dy;
                    if (shift.sqrMagnitude < 0.0025f) continue;
                    var iw = mf.transform.worldToLocalMatrix;
                    var nv = (Vector3[])v.Clone();
                    foreach (var id in verts) nv[id] = iw.MultiplyPoint3x4(w.MultiplyPoint3x4(v[id]) + shift);
                    string path = AssetDatabase.GetAssetPath(src);
                    var dst = path.StartsWith("Assets/Sidney/Town/Generated/", StringComparison.Ordinal) ? src : Object.Instantiate(src);
                    dst.vertices = nv; dst.RecalculateBounds(); dst.RecalculateNormals();
                    if (dst != src)
                    {
                        dst.name = src.name + "_stairs";
                        string to = OutDir + "/" + San(mf.name) + "_stairs.asset";
                        if (AssetDatabase.LoadAssetAtPath<Mesh>(to)) AssetDatabase.DeleteAsset(to);
                        AssetDatabase.CreateAsset(dst, to);
                    }
                    else EditorUtility.SetDirty(dst);
                    foreach (var mc in mf.GetComponents<MeshCollider>())
                        if (mc.sharedMesh == src || mc.sharedMesh == dst) { mc.sharedMesh = null; mc.sharedMesh = dst; }
                    mf.sharedMesh = dst; src = dst; v = nv;
                    clusters++; moved += verts.Count;
                    Log.Add("stairs: cluster at " + c0.ToString("F2") + " shift " + shift.ToString("F3") + " n=" + group.Count + " in " + mf.name);
                }
            }
            DiagnoseStairSizedObjects();
            new GameObject("Repaired stairs v1").transform.SetParent(town, false);
            Log.Add("stairs: " + clusters + " flights snapped (" + moved + " vertices)");
        }

        static void DiagnoseStairSizedObjects()
        {
            foreach (var r in town.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || SidneyRebuild.InKit(r.transform)) continue;
                string n = r.name;
                if (n.IndexOf("shrub", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("bench", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("boulder", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("picnic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("planter", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    n.IndexOf("rock", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                var b = r.bounds;
                float longA = Mathf.Max(b.size.x, b.size.z), shortA = Mathf.Min(b.size.x, b.size.z);
                if (b.size.y < 0.35f || b.size.y > 1.35f || longA < 1.2f || longA > 4.5f || shortA < 0.45f || shortA > 2.2f) continue;
                if (b.min.y < -0.3f || b.min.y > 1.1f || b.center.y > 2.2f) continue;
                Log.Add("stairs-sized " + n + " at " + b.center.ToString("F2") + " size " + b.size.ToString("F2") + " minY " + b.min.y.ToString("F2"));
            }
        }

        /// <summary>Issue 4: height seams where the shingle overlays meet the original beach. Rebuild the
        /// coastal transition from sampled ground heights instead of the fixed y=.16 / sea plane, and
        /// keep the generated strip from floating above a lower beach.</summary>
        static void RepairShorelineSeams()
        {
            if (town.Find("Repaired shoreline seams v1")) { Log.Add("shoreline: already applied"); return; }
            var previous = town.Find("Ground coastal transition");
            if (!previous)
            {
                Log.Add("shoreline: no generated coastal transition to retarget");
                new GameObject("Repaired shoreline seams v1").transform.SetParent(town, false);
                return;
            }
            var shingle = AssetDatabase.LoadAssetAtPath<Material>(SidneyTownEnvironment.Folder + "/M_CoastalShingle.mat");
            var wet = AssetDatabase.LoadAssetAtPath<Material>(SidneyTownEnvironment.Folder + "/M_CoastalWetShingle.mat");
            if (!shingle || !wet)
            {
                Log.Add("shoreline: coastal materials missing; left existing transition");
                new GameObject("Repaired shoreline seams v1").transform.SetParent(town, false);
                return;
            }
            Object.DestroyImmediate(previous.gameObject);
            Physics.SyncTransforms();
            var vertices = new List<Vector3>(); var dry = new List<int>(); var wetTris = new List<int>();
            const int rows = 48;
            int skipped = 0;
            for (int row = 0; row <= rows; row++)
            {
                float z = -88f - row * 3.4f;
                float irregular = Mathf.Sin(row * 0.81f) * 0.18f + Mathf.Cos(row * 1.71f) * 0.10f;
                var land = SampleShore(new Vector3(-4.05f, 0, z), 0.12f, 0.22f);
                var mid = SampleShore(new Vector3(-2.55f + irregular, 0, z), sea + 0.35f, 0.05f);
                var water = new Vector3(1.55f + irregular * 1.6f, sea - 0.12f, z);
                if (float.IsNaN(land.y)) { land = new Vector3(-4.05f, 0.15f, z); skipped++; }
                if (float.IsNaN(mid.y)) mid = new Vector3(-2.55f + irregular, Mathf.Lerp(land.y, sea, 0.55f), z);
                mid.y = Mathf.Clamp(mid.y, sea + 0.08f, land.y - 0.04f);
                vertices.Add(land); vertices.Add(mid); vertices.Add(water);
                if (row == 0) continue;
                int i = (row - 1) * 3;
                dry.AddRange(new[] { i, i + 4, i + 3, i, i + 1, i + 4 });
                wetTris.AddRange(new[] { i + 1, i + 5, i + 4, i + 1, i + 2, i + 5 });
            }
            var mesh = new Mesh { name = "CoastalShingleTransition_v2", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices); mesh.subMeshCount = 2; mesh.SetTriangles(dry, 0); mesh.SetTriangles(wetTris, 1);
            mesh.SetUVs(0, vertices.Select(p => new Vector2(p.x * 0.45f, p.z * 0.45f)).ToList());
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            string path = OutDir + "/CoastalShingleTransition_v2.asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject("Ground coastal transition"); go.transform.SetParent(town, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { shingle, wet };
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            new GameObject("Repaired shoreline seams v1").transform.SetParent(town, false);
            Log.Add("shoreline: rebuilt coastal transition from sampled ground; fallback rows=" + skipped);
        }

        static Vector3 SampleShore(Vector3 p, float minY, float maxY)
        {
            float best = float.NaN;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, 6, p.z), Vector3.down, 12f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (!(h.collider is MeshCollider) || h.normal.y <= 0.45f) continue;
                if (h.collider.name.IndexOf("transition", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (h.collider.name.IndexOf("shingle", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (h.collider.name.IndexOf("apron", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (float.IsNaN(best) || h.point.y > best) best = h.point.y;
            }
            if (float.IsNaN(best)) return new Vector3(p.x, float.NaN, p.z);
            p.y = Mathf.Clamp(best, minY, maxY);
            return p;
        }

        // ------------------------------------------------------------------ pass 2
        // Pass 2 repairs the exact triangles behind the five screenshot defects, found by ray-picking the screenshot
        // views (the first pass above aimed at roof materials, Ground stair heuristics and the marina gangway).
        // It edits only the listed triangles/vertices of three generated meshes and adds three small closing meshes.

        [MenuItem("Sidney Harbor/Repair screenshot geometry (pass 2)")]
        public static void ApplyPass2()
        {
            Log.Clear();
            Directory.CreateDirectory(OutDir);
            Directory.CreateDirectory(Reports);
            var scene = EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            town = GameObject.Find("Sidney (town)")?.transform;
            if (!town) throw new InvalidOperationException("SidneyGeometryFix needs the saved Sidney scene.");
            sea = SidneyTownBuilder.LoadLayout().F("seaY", -1.7f);
            Physics.SyncTransforms();
            var before = BeaconSignature();
            RemoveMarketNeighbourWall();
            RemoveBeaconLotWalls();
            ReseatCoveStairs();
            FillPlazaBeachGap();
            CloseCoveSouthEdge();
            CapBreakwaterRoot();
            Physics.SyncTransforms();
            if (!before.SequenceEqual(BeaconSignature()))
                throw new InvalidOperationException("Beacon building transforms changed; scene has not been saved.");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            File.WriteAllLines(Reports + "/repair-pass2.txt", Log);
            foreach (var l in Log) Debug.Log("SIDNEY_GEOM2 " + l);
        }

        static MeshFilter ChunkFilter(string name)
        {
            var chunks = town.Find("Town chunks");
            return chunks ? chunks.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m.name == name) : null;
        }

        static bool Generated(Mesh m) => m && SidneyMeshRepair.CanRead(m) &&
            AssetDatabase.GetAssetPath(m).StartsWith("Assets/Sidney/Town/Generated/", StringComparison.Ordinal);

        static Vector3[] WorldVerts(MeshFilter mf)
        {
            var v = mf.sharedMesh.vertices; var w = mf.transform.localToWorldMatrix;
            for (int i = 0; i < v.Length; i++) v[i] = w.MultiplyPoint3x4(v[i]);
            return v;
        }

        static int[] SubsOf(MeshRenderer mr, string material) => Enumerable.Range(0, mr.sharedMaterials.Length)
            .Where(i => mr.sharedMaterials[i] && mr.sharedMaterials[i].name == material).ToArray();

        static bool Near(Vector3 a, Vector3 b) => (a - b).sqrMagnitude <= 0.03f * 0.03f;

        /// <summary>The triangle (start index into the submesh) whose world corners are p, q, r in any order.</summary>
        static bool FindTriangle(Mesh mesh, Vector3[] w, IEnumerable<int> subs, Vector3 p, Vector3 q, Vector3 r, out int sub, out int start)
        {
            foreach (int s in subs)
            {
                var tri = mesh.GetTriangles(s);
                for (int t = 0; t < tri.Length; t += 3)
                {
                    var c = new[] { w[tri[t]], w[tri[t + 1]], w[tri[t + 2]] };
                    if (new[] { p, q, r }.All(x => c.Any(y => Near(x, y)))) { sub = s; start = t; return true; }
                }
            }
            sub = -1; start = -1; return false;
        }

        /// <summary>Highest point of the given submeshes straight above/below (x, z), or NaN.</summary>
        static float SurfaceY(Mesh mesh, Vector3[] w, IEnumerable<int> subs, float x, float z)
        {
            float best = float.NaN;
            foreach (int s in subs)
            {
                var tri = mesh.GetTriangles(s);
                for (int t = 0; t < tri.Length; t += 3)
                {
                    var a = w[tri[t]]; var b = w[tri[t + 1]]; var c = w[tri[t + 2]];
                    float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(d) < 1e-6f) continue;
                    float l1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
                    float l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                    float l3 = 1 - l1 - l2;
                    if (l1 < -1e-4f || l2 < -1e-4f || l3 < -1e-4f) continue;
                    float y = l1 * a.y + l2 * b.y + l3 * c.y;
                    if (float.IsNaN(best) || y > best) best = y;
                }
            }
            return best;
        }

        /// <summary>uv of a point on the ground plane, continuing the mapping of a reference triangle (x, z).</summary>
        static Func<Vector3, Vector2> PlanarUv(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            float d = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            return p =>
            {
                float s = ((p.x - a.x) * (c.z - a.z) - (c.x - a.x) * (p.z - a.z)) / d;
                float t = ((b.x - a.x) * (p.z - a.z) - (p.x - a.x) * (b.z - a.z)) / d;
                return ua + (ub - ua) * s + (uc - ua) * t;
            };
        }

        /// <summary>uv of a point on an upright face, from (distance along the reference wall, height).</summary>
        static Func<float, float, Vector2> WallUv(Vector3[] refPts, Vector2[] refUv, Vector3 origin, Vector3 dir)
        {
            var q = refPts.Select(p => new Vector3(Vector3.Dot(new Vector3(p.x - origin.x, 0, p.z - origin.z), dir), 0, p.y)).ToArray();
            var f = PlanarUv(q[0], q[1], q[2], refUv[0], refUv[1], refUv[2]);
            return (s, y) => f(new Vector3(s, 0, y));
        }

        /// <summary>Flat-shaded triangles in world space, one submesh per material.</summary>
        class Piece
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Vector4> uv = new List<Vector4>();
            public readonly List<Color> col = new List<Color>();
            public readonly List<List<int>> tris = new List<List<int>>();
            public readonly List<Material> mats = new List<Material>();
            /// <summary>UV0.zw of the chunk vertex this piece continues (the town chunks carry a 4-component UV0).</summary>
            public Vector2 zw;
            public int Sub(Material m)
            {
                int i = mats.IndexOf(m);
                if (i < 0) { mats.Add(m); tris.Add(new List<int>()); i = mats.Count - 1; }
                return i;
            }
            /// <summary>One triangle wound so its front face points along 'facing'.</summary>
            public void Tri(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 facing, Func<Vector3, Vector2> map, Color color)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), facing) < 0) { var t = b; b = c; c = t; }
                int k = v.Count; v.Add(a); v.Add(b); v.Add(c);
                foreach (var q in new[] { a, b, c }) { var m = map(q); uv.Add(new Vector4(m.x, m.y, zw.x, zw.y)); }
                col.Add(color); col.Add(color); col.Add(color);
                tris[sub].AddRange(new[] { k, k + 1, k + 2 });
            }
            /// <summary>An upright strip from 'from' to 'to' (tops at their heights) down to bottom(x, z).</summary>
            public void Face(int sub, Vector3 from, Vector3 to, Vector3 facing, Func<float, float, float> bottom,
                Func<float, float, Vector2> wallUv, float s0, Color color)
            {
                var d = to - from; d.y = 0; float len = d.magnitude; int n = Mathf.Max(1, Mathf.CeilToInt(len));
                Func<Vector3, Vector2> map = q => wallUv(s0 + new Vector2(q.x - from.x, q.z - from.z).magnitude, q.y);
                for (int i = 0; i < n; i++)
                {
                    var a0 = Vector3.Lerp(from, to, i / (float)n); var a1 = Vector3.Lerp(from, to, (i + 1) / (float)n);
                    var b0 = new Vector3(a0.x, bottom(a0.x, a0.z), a0.z); var b1 = new Vector3(a1.x, bottom(a1.x, a1.z), a1.z);
                    Tri(sub, a0, a1, b1, facing, map, color);
                    Tri(sub, a0, b1, b0, facing, map, color);
                }
            }
        }

        /// <summary>Save the piece as its own mesh asset and object beside the town chunks, with the chunk's layer,
        /// static flags, shadows and a matching mesh collider.</summary>
        static void Emit(Piece p, string name, MeshRenderer like)
        {
            var mesh = new Mesh { name = name.Replace(' ', '_'), indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(p.v); mesh.SetUVs(0, p.uv); mesh.SetColors(p.col);
            mesh.subMeshCount = p.tris.Count;
            for (int s = 0; s < p.tris.Count; s++) mesh.SetTriangles(p.tris[s], s);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            string path = OutDir + "/" + mesh.name + ".asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject(name);
            go.transform.SetParent(town, true);
            go.layer = like.gameObject.layer;
            GameObjectUtility.SetStaticEditorFlags(go, GameObjectUtility.GetStaticEditorFlags(like.gameObject));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = p.mats.ToArray();
            mr.shadowCastingMode = like.shadowCastingMode; mr.receiveShadows = like.receiveShadows;
            go.AddComponent<MeshCollider>().sharedMesh = mesh;
            Log.Add(name + ": " + p.v.Count / 3 + " triangles -> " + path);
        }

        static Vector3 CrossXZ(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1)
        {
            float d = (a1.x - a0.x) * (b1.z - b0.z) - (a1.z - a0.z) * (b1.x - b0.x);
            float t = ((b0.x - a0.x) * (b1.z - b0.z) - (b0.z - a0.z) * (b1.x - b0.x)) / d;
            return Vector3.Lerp(a0, a1, t);
        }

        static Color ColorOf(Mesh m, int vertex) { var c = m.colors; return c.Length > vertex ? c[vertex] : Color.white; }

        static Vector2 ZwOf(Mesh m, int vertex)
        {
            var uv = new List<Vector4>(); m.GetUVs(0, uv);
            return uv.Count > vertex ? new Vector2(uv[vertex].z, uv[vertex].w) : Vector2.zero;
        }

        /// <summary>Issue 1: the giant red triangle between Fresh Market and cozy_apartment_1 is the west wall of the old
        /// building on the apartment's lot (x = -77.8, 0.15..18.25 m), left standing by the lot cut; the storefront polish
        /// then gave only one of its two triangles a back face, so from the street it reads as half a quad. Drop that wall
        /// with its cornice, top trim, corner pilaster and facade slivers on the same lot edge. The market's own east wall
        /// (M_Shingle at x = -77.8, up to 7.65 m), its trims and its corner pier stay.</summary>
        static void RemoveMarketNeighbourWall()
        {
            var mf = ChunkFilter("Buildings_-1_-1"); var mr = mf ? mf.GetComponent<MeshRenderer>() : null; var src = mf ? mf.sharedMesh : null;
            if (!mr || !Generated(src)) { Log.Add("market wall: skipped, Buildings_-1_-1 has no generated readable mesh"); return; }
            var mats = mr.sharedMaterials; var w = WorldVerts(mf);
            var subs = new List<List<int>>(); int removed = 0;
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tri = src.GetTriangles(s); var keep = new List<int>(tri.Length);
                string mat = s < mats.Length && mats[s] ? mats[s].name : "";
                bool wallMat = mat == "M_Brick" || mat == "M_Plaster" || mat == "M_Trim";
                for (int t = 0; t < tri.Length; t += 3)
                {
                    var p = new[] { w[tri[t]], w[tri[t + 1]], w[tri[t + 2]] };
                    bool lot = wallMat && p.All(q => q.x >= -77.86f && q.x <= -76.85f && q.z >= -36.6f && q.z <= -12.28f);
                    if (lot && mat == "M_Trim" && p.Min(q => q.y) < 18f) lot = false;
                    if (lot && p.All(q => q.x >= -78.1f && q.x <= -77.5f && q.z >= -12.52f) && p.Max(q => q.y) <= 4.8f) lot = false;
                    if (lot)
                    {
                        Log.Add("market wall: drop sub " + s + " " + mat + " tri " + t / 3 + " " + p[0].ToString("F2") + " " + p[1].ToString("F2") + " " + p[2].ToString("F2"));
                        removed++; continue;
                    }
                    keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]);
                }
                subs.Add(keep);
            }
            if (removed == 0) { Log.Add("market wall: nothing left to remove (already applied)"); return; }
            if (removed > 40) { Log.Add("market wall: " + removed + " matches is more than the leftover wall; mesh left unchanged"); return; }
            Commit(mf, src, subs, "_noneighbour");
            var mc = mf.GetComponent<MeshCollider>();
            Log.Add("market wall: removed " + removed + " triangles from " + AssetDatabase.GetAssetPath(src)
                + "; collider mesh " + (mc && mc.sharedMesh ? AssetDatabase.GetAssetPath(mc.sharedMesh) : "none"));
        }

        /// <summary>The same leftover as issue 1 on three more Beacon Avenue lots that now hold kit buildings: the old
        /// building's side wall (one triangle of its quad back-faced by the storefront polish), cornice, top trim, corner
        /// pilaster and facade slivers. x = the wall plane, side = +1/-1 towards the replaced lot, top = old wall height.</summary>
        static readonly (string chunk, float x, int side, float z0, float z1, float top)[] BeaconLotWalls =
        {
            ("Buildings_-1_-1", -51.8f, -1, -36.5f, -12.5f, 17.35f),
            ("Buildings_-2_0", -130.8f, -1, 12.5f, 36.5f, 14.2f),
            ("Buildings_-2_-1", -147.8f, +1, -36.5f, -12.5f, 14.2f),
        };

        static void RemoveBeaconLotWalls()
        {
            foreach (var wall in BeaconLotWalls)
            {
                string tag = "lot wall " + wall.chunk + " x " + wall.x;
                var mf = ChunkFilter(wall.chunk); var mr = mf ? mf.GetComponent<MeshRenderer>() : null; var src = mf ? mf.sharedMesh : null;
                if (!mr || !Generated(src)) { Log.Add(tag + ": skipped, no generated readable mesh"); continue; }
                float lo = wall.side > 0 ? wall.x - 0.06f : wall.x - 1.0f, hi = wall.side > 0 ? wall.x + 1.0f : wall.x + 0.06f;
                var mats = mr.sharedMaterials; var w = WorldVerts(mf);
                var subs = new List<List<int>>(); int removed = 0;
                for (int s = 0; s < src.subMeshCount; s++)
                {
                    var tri = src.GetTriangles(s); var keep = new List<int>(tri.Length);
                    string mat = s < mats.Length && mats[s] ? mats[s].name : "";
                    bool wallMat = mat == "M_Brick" || mat == "M_Plaster" || mat == "M_Trim";
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        var p = new[] { w[tri[t]], w[tri[t + 1]], w[tri[t + 2]] };
                        bool lot = wallMat && p.All(q => q.x >= lo && q.x <= hi && q.z >= wall.z0 - 0.3f && q.z <= wall.z1 + 0.3f);
                        if (lot && mat == "M_Trim" && p.Min(q => q.y) < wall.top + 0.7f) lot = false;   // the shops' own trims
                        if (lot && p.Max(q => q.y) <= 4.8f) lot = false;                                // ground-floor piers
                        if (lot && p.All(q => Mathf.Abs(q.x - wall.x) < 0.06f) && p.Max(q => q.y) <= 7.75f) lot = false;   // the neighbour shop's side wall
                        if (lot)
                        {
                            Log.Add(tag + ": drop sub " + s + " " + mat + " tri " + t / 3 + " " + p[0].ToString("F2") + " " + p[1].ToString("F2") + " " + p[2].ToString("F2"));
                            removed++; continue;
                        }
                        keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]);
                    }
                    subs.Add(keep);
                }
                if (removed == 0) { Log.Add(tag + ": nothing left to remove (already applied)"); continue; }
                if (removed > 40) { Log.Add(tag + ": " + removed + " matches is more than the leftover wall; mesh left unchanged"); continue; }
                Commit(mf, src, subs, "_noneighbour");
                Log.Add(tag + ": removed " + removed + " triangles from " + AssetDatabase.GetAssetPath(src));
            }
        }

        /// <summary>Issue 2: the beach steps at the cove's back wall (x -15.8..-14.2, z -34.75..-32.25) are four 0.12 m
        /// slabs at the old promenade level (tops .18/.13/.08/.03); the shingle beach slopes away below them, so they float
        /// up to 0.33 m over it, stop 0.2 m short of the wall face and 0.42 m under its top. Move the flight back against
        /// the wall and spread the four treads from the beach to the wall top, each block reaching into the shingle.
        /// The flight's own ramp collider is laid along the new nosings.</summary>
        static void ReseatCoveStairs()
        {
            var mf = ChunkFilter("Ground_-1_-1"); var mr = mf ? mf.GetComponent<MeshRenderer>() : null; var src = mf ? mf.sharedMesh : null;
            if (!mr || !Generated(src)) { Log.Add("cove stairs: skipped, Ground_-1_-1 has no generated readable mesh"); return; }
            var w = WorldVerts(mf);
            float[] tops = { .18f, .13f, .08f, .03f }, bottoms = { .06f, .01f, -.04f, -.09f };
            var level = new Dictionary<int, (int slab, bool top)>(); int tris = 0; bool moved = false;
            foreach (int s in SubsOf(mr, "M_ConcreteSmooth"))
            {
                var tri = src.GetTriangles(s);
                for (int t = 0; t < tri.Length; t += 3)
                {
                    var ids = new[] { tri[t], tri[t + 1], tri[t + 2] };
                    if (!ids.All(i => w[i].x >= -16.05f && w[i].x <= -14.15f && w[i].z >= -34.8f && w[i].z <= -32.2f && w[i].y > -0.6f && w[i].y < 0.65f)) continue;
                    if (ids.Any(i => w[i].y > 0.5f || w[i].y < -0.5f)) moved = true;
                    tris++;
                    foreach (int i in ids)
                    {
                        int hit = -1; bool top = false;
                        for (int k = 0; k < 4; k++)
                        {
                            if (Mathf.Abs(w[i].y - tops[k]) < 0.006f) { hit = k; top = true; }
                            else if (Mathf.Abs(w[i].y - bottoms[k]) < 0.006f) { hit = k; top = false; }
                        }
                        if (hit < 0) { if (!moved) Log.Add("cove stairs: unexpected vertex " + w[i].ToString("F3")); continue; }
                        level[i] = (hit, top);
                    }
                }
            }
            if (moved) { Log.Add("cove stairs: already seated"); return; }
            if (tris != 48 || level.Count != 144)
            {
                Log.Add("cove stairs: expected 48 triangles / 144 vertices of four slabs, found " + tris + " / " + level.Count + "; mesh left unchanged");
                return;
            }
            var shingle = SubsOf(mr, "M_CoastalShingle").Concat(SubsOf(mr, "M_CoastalWetShingle")).ToArray();
            float wallX = -16f, wallTop = float.NaN;
            foreach (int s in SubsOf(mr, "M_Stone"))
                foreach (int i in src.GetTriangles(s))
                    if (Mathf.Abs(w[i].x - wallX) < 0.03f && w[i].z <= -12.9f && w[i].z >= -54.1f && (float.IsNaN(wallTop) || w[i].y > wallTop)) wallTop = w[i].y;
            float footX = -14.4f, zMid = -33.5f;
            float foot = SurfaceY(src, w, shingle, footX, zMid);
            if (float.IsNaN(wallTop) || float.IsNaN(foot) || wallTop < 0.4f || wallTop > 0.9f || foot < -0.9f || foot > 0f)
            {
                Log.Add("cove stairs: wall top " + wallTop + " / beach " + foot + " out of range; mesh left unchanged");
                return;
            }
            float rise = (wallTop - foot) / 4f, deep = foot - 0.13f;
            // UV0 of the town chunks is a 4-component channel: edit xy only and write it back with the same layout
            var v = src.vertices; var uv = new List<Vector4>(); src.GetUVs(0, uv); var iw = mf.transform.worldToLocalMatrix;
            // texel density of an old tread top, reused for a box projection on the taller blocks
            float density = 0f;
            if (uv.Count == v.Length)
                foreach (int s in SubsOf(mr, "M_ConcreteSmooth"))
                {
                    var tri = src.GetTriangles(s);
                    for (int t = 0; t < tri.Length && density == 0f; t += 3)
                    {
                        if (!Enumerable.Range(0, 3).All(c => level.TryGetValue(tri[t + c], out var l) && l.slab == 0 && l.top)) continue;
                        int a = tri[t], b = tri[t + 1], c2 = tri[t + 2];
                        Vector2 ua = uv[a], ub = uv[b], uc = uv[c2];
                        density = ((ub - ua).magnitude / (w[b] - w[a]).magnitude + (uc - ua).magnitude / (w[c2] - w[a]).magnitude
                            + (uc - ub).magnitude / (w[c2] - w[b]).magnitude) / 3f;
                    }
                }
            foreach (int s in SubsOf(mr, "M_ConcreteSmooth"))
            {
                var tri = src.GetTriangles(s);
                for (int t = 0; t < tri.Length; t += 3)
                {
                    if (!level.ContainsKey(tri[t])) continue;
                    var n = Vector3.Cross(w[tri[t + 1]] - w[tri[t]], w[tri[t + 2]] - w[tri[t]]);
                    for (int c = 0; c < 3; c++)
                    {
                        int i = tri[t + c]; var (slab, top) = level[i];
                        var p = new Vector3(w[i].x - 0.2f, top ? wallTop - slab * rise : deep, w[i].z);
                        v[i] = iw.MultiplyPoint3x4(p);
                        if (density > 0)
                        {
                            var xy = Mathf.Abs(n.y) > 0.5f ? new Vector2(p.x, p.z) * density
                                : Mathf.Abs(n.x) > 0.5f ? new Vector2(p.z, p.y) * density : new Vector2(p.x, p.y) * density;
                            uv[i] = new Vector4(xy.x, xy.y, uv[i].z, uv[i].w);
                        }
                    }
                }
            }
            src.vertices = v;
            if (density > 0) src.SetUVs(0, uv);
            src.RecalculateBounds();
            EditorUtility.SetDirty(src);
            foreach (var mc in mf.GetComponents<MeshCollider>())
                if (mc.sharedMesh == src) { mc.sharedMesh = null; mc.sharedMesh = src; }
            Log.Add("cove stairs: 4 treads moved 0.2 m onto the wall face (x " + wallX + ") and spread from beach " + foot.ToString("F3")
                + " to wall top " + wallTop.ToString("F3") + " (rise " + rise.ToString("F3") + " m, blocks down to " + deep.ToString("F3") + ") in " + AssetDatabase.GetAssetPath(src));

            var ramp = town.GetComponentsInChildren<BoxCollider>(true).FirstOrDefault(b => b.name == "Collider ramp" &&
                Vector3.Distance(b.transform.position, new Vector3(-15f, -0.1f, zMid)) < 0.6f);
            if (!ramp) { Log.Add("cove stairs: no layout ramp collider found at the flight"); return; }
            var low = new Vector3(footX, foot, zMid); var high = new Vector3(wallX, wallTop, zMid);
            var d = high - low; var up = new Vector3(d.y, -d.x, 0).normalized;
            string was = ramp.transform.position.ToString("F3") + " " + ramp.transform.eulerAngles.ToString("F1") + " " + ramp.size.ToString("F2");
            ramp.transform.SetPositionAndRotation((low + high) * 0.5f - up * 0.1f, Quaternion.LookRotation(Vector3.forward, up));
            ramp.center = Vector3.zero; ramp.size = new Vector3(d.magnitude, 0.2f, 2.5f);
            Log.Add("cove stairs: ramp collider " + was + " -> " + ramp.transform.position.ToString("F3") + " " + ramp.transform.eulerAngles.ToString("F1") + " " + ramp.size.ToString("F2"));
        }

        /// <summary>Issue 3: between the pier plaza (pavers, y .15) and the north end of the cove beach the chunk has only
        /// one paver triangle, (-13.2,-8)(8,-8)(-13.2,-13.3); its long edge leaves a wedge open down to the water (the white
        /// or teal band seen from the plaza and from the beach). Pave the wedge up to the seawall coping and the beach edge
        /// and close the 0.15 m..beach drop with a low concrete face.</summary>
        static void FillPlazaBeachGap()
        {
            const string name = "Ground plaza beach edge";
            if (town.Find(name)) { Log.Add("plaza gap: already applied"); return; }
            var g = ChunkFilter("Ground_-1_-1"); var gr = g ? g.GetComponent<MeshRenderer>() : null;
            var s0 = ChunkFilter("Ground_0_-1"); var sr = s0 ? s0.GetComponent<MeshRenderer>() : null;
            if (!gr || !sr || !SidneyMeshRepair.CanRead(g.sharedMesh) || !SidneyMeshRepair.CanRead(s0.sharedMesh)) { Log.Add("plaza gap: skipped, chunks missing"); return; }
            Mesh gm = g.sharedMesh, sm = s0.sharedMesh; var gw = WorldVerts(g); var sw = WorldVerts(s0);
            var A = new Vector3(8f, .15f, -8f); var C = new Vector3(-13.2f, .15f, -13.3f);
            var B = new Vector3(2f, .15f, -13f); var Ain = new Vector3(7.74f, .15f, -7.69f); var Bin = new Vector3(1.74f, .15f, -12.69f);
            if (!FindTriangle(gm, gw, SubsOf(gr, "M_Pavers"), new Vector3(-13.2f, .15f, -8f), A, C, out int pSub, out int pt))
            { Log.Add("plaza gap: paver triangle (-13.2,-8)(8,-8)(-13.2,-13.3) not found; skipped"); return; }
            if (!FindTriangle(sm, sw, SubsOf(sr, "M_ConcreteSmooth"), Ain, B, Bin, out _, out _))
            { Log.Add("plaza gap: seawall coping (7.74,-7.69)(2,-13)(1.74,-12.69) not found; skipped"); return; }
            if (!FindTriangle(sm, sw, SubsOf(sr, "M_ConcreteSmooth"), new Vector3(8f, -4.5f, -8f), A, B, out int cSub, out int ct))
            { Log.Add("plaza gap: seawall face (8,-4.5,-8)(8,.15,-8)(2,.15,-13) not found; skipped"); return; }
            var shingle = SubsOf(gr, "M_CoastalShingle").Concat(SubsOf(gr, "M_CoastalWetShingle")).ToArray();
            // the beach lies south of this edge: sample just inside it
            Func<float, float, float> beach = (x, z) => { float y = SurfaceY(gm, gw, shingle, x, z - 0.06f); return (float.IsNaN(y) ? sea : y) - 0.12f; };
            if (float.IsNaN(SurfaceY(gm, gw, shingle, B.x - 0.05f, B.z - 0.06f)) || float.IsNaN(SurfaceY(gm, gw, shingle, C.x, C.z - 0.06f)))
            { Log.Add("plaza gap: beach edge not found under (2,-13)..(-13.2,-13.3); skipped"); return; }
            var I = CrossXZ(Ain, Bin, A, C); I.y = .15f;

            var piece = new Piece();
            var ptri = gm.GetTriangles(pSub); var guv = gm.uv;
            var paverUv = guv.Length == gm.vertexCount ? PlanarUv(gw[ptri[pt]], gw[ptri[pt + 1]], gw[ptri[pt + 2]], guv[ptri[pt]], guv[ptri[pt + 1]], guv[ptri[pt + 2]])
                : (Func<Vector3, Vector2>)(q => new Vector2(q.x, q.z) * 0.25f);
            int ps = piece.Sub(gr.sharedMaterials[pSub]); var pc = ColorOf(gm, ptri[pt]);
            piece.zw = ZwOf(gm, ptri[pt]);
            piece.Tri(ps, I, Bin, C, Vector3.up, paverUv, pc);
            piece.Tri(ps, Bin, B, C, Vector3.up, paverUv, pc);
            var ctri = sm.GetTriangles(cSub); var suv = sm.uv;
            var refP = new[] { sw[ctri[ct]], sw[ctri[ct + 1]], sw[ctri[ct + 2]] };
            var dir = (B - A); dir.y = 0; dir.Normalize();
            var wallUv = suv.Length == sm.vertexCount ? WallUv(refP, new[] { suv[ctri[ct]], suv[ctri[ct + 1]], suv[ctri[ct + 2]] }, A, dir)
                : (s, y) => new Vector2(s, y) * 0.25f;
            float sAtB = Vector3.Dot(new Vector3(B.x - A.x, 0, B.z - A.z), dir);
            piece.zw = ZwOf(sm, ctri[ct]);
            piece.Face(piece.Sub(sr.sharedMaterials[cSub]), B, C, Vector3.back, beach, wallUv, sAtB, ColorOf(sm, ctri[ct]));
            Emit(piece, name, gr);
            Log.Add("plaza gap: paved " + I.ToString("F2") + " " + Bin.ToString("F2") + " " + B.ToString("F2") + " " + C.ToString("F2")
                + "; beach face from " + beach(B.x - 0.05f, B.z).ToString("F2") + " to " + beach(C.x, C.z).ToString("F2"));
        }

        /// <summary>Issue 4: at the south end of the cove the promenade pavers stop on the diagonal (-16,-50)..(-0.5,-56)
        /// with no face down to the lower shingle, and the old revetment triangle (-4.85,-4.5,-52.79)(0,.15,-54)(-1.5,.15,-60)
        /// fills the corner up to promenade level: from the beach it is a grey wedge standing out of the shingle with water
        /// (the white strip) showing under the paver edge. Drop that triangle, pave the corner it covered and close the
        /// paver edge with a low concrete face down to the beach and a seawall face down to the water.</summary>
        static void CloseCoveSouthEdge()
        {
            const string name = "Ground cove south edge";
            if (town.Find(name)) { Log.Add("cove south edge: already applied"); return; }
            var g = ChunkFilter("Ground_-1_-1"); var gr = g ? g.GetComponent<MeshRenderer>() : null;
            var r = ChunkFilter("Ground_0_-1"); var rr = r ? r.GetComponent<MeshRenderer>() : null;
            if (!gr || !rr || !SidneyMeshRepair.CanRead(g.sharedMesh) || !Generated(r.sharedMesh)) { Log.Add("cove south edge: skipped, chunks missing"); return; }
            Mesh gm = g.sharedMesh, rm = r.sharedMesh; var gw = WorldVerts(g); var rw = WorldVerts(r);
            var P = new Vector3(-16f, .15f, -50f); var S = new Vector3(-0.5f, .15f, -56f); var R = new Vector3(0f, .15f, -54f);
            if (!FindTriangle(gm, gw, SubsOf(gr, "M_Pavers"), S, new Vector3(-20f, .15f, -50f), P, out int pSub, out int pt))
            { Log.Add("cove south edge: paver triangle (-0.5,-56)(-20,-50)(-16,-50) not found; skipped"); return; }
            var rockA = new Vector3(-4.85f, -4.5f, -52.79f); var rockC = new Vector3(-1.5f, .15f, -60f);
            if (!FindTriangle(rm, rw, SubsOf(rr, "M_Rock"), rockA, R, rockC, out int rSub, out int rt))
            { Log.Add("cove south edge: revetment triangle in Ground_0_-1 not found; skipped"); return; }
            var conc = SubsOf(gr, "M_ConcreteSmooth");
            var seawallTop = new Vector3(-3f, .15f, -66f);
            if (!FindTriangle(gm, gw, conc, new Vector3(-3f, -4.5f, -66f), seawallTop, new Vector3(-3.5f, .15f, -73f), out int cSub, out int ct))
            { Log.Add("cove south edge: seawall (-3,-66)..(-3.5,-73) not found; skipped"); return; }
            var shingle = SubsOf(gr, "M_CoastalShingle").Concat(SubsOf(gr, "M_CoastalWetShingle")).ToArray();
            // the beach lies north of this edge: sample just inside it
            Func<float, float, float> beach = (x, z) => { float y = SurfaceY(gm, gw, shingle, x, z + 0.06f); return (float.IsNaN(y) ? sea : y) - 0.12f; };
            var Q = Vector3.Lerp(P, S, (-54f - P.z) / (S.z - P.z));
            if (float.IsNaN(SurfaceY(gm, gw, shingle, Q.x, Q.z + 0.05f)) || float.IsNaN(SurfaceY(gm, gw, shingle, R.x - 0.05f, R.z + 0.05f)))
            { Log.Add("cove south edge: shingle edge not found at z -54; skipped"); return; }

            var piece = new Piece();
            var ptri = gm.GetTriangles(pSub); var guv = gm.uv;
            var paverUv = guv.Length == gm.vertexCount ? PlanarUv(gw[ptri[pt]], gw[ptri[pt + 1]], gw[ptri[pt + 2]], guv[ptri[pt]], guv[ptri[pt + 1]], guv[ptri[pt + 2]])
                : (Func<Vector3, Vector2>)(q => new Vector2(q.x, q.z) * 0.25f);
            piece.zw = ZwOf(gm, ptri[pt]);
            piece.Tri(piece.Sub(gr.sharedMaterials[pSub]), Q, R, S, Vector3.up, paverUv, ColorOf(gm, ptri[pt]));
            var ctri = gm.GetTriangles(cSub);
            var refP = new[] { gw[ctri[ct]], gw[ctri[ct + 1]], gw[ctri[ct + 2]] };
            var along = new Vector3(-0.5f, 0, -7f).normalized;
            var wallUv = guv.Length == gm.vertexCount ? WallUv(refP, new[] { guv[ctri[ct]], guv[ctri[ct + 1]], guv[ctri[ct + 2]] }, seawallTop, along)
                : (s, y) => new Vector2(s, y) * 0.25f;
            int cs = piece.Sub(gr.sharedMaterials[cSub]); var cc = ColorOf(gm, ctri[ct]);
            piece.zw = ZwOf(gm, ctri[ct]);
            var towardBeach = new Vector3(0.25f, 0, 1f).normalized;
            piece.Face(cs, P, Q, towardBeach, beach, wallUv, 0f, cc);
            piece.Face(cs, Q, R, Vector3.forward, beach, wallUv, (Q - P).magnitude, cc);
            piece.Face(cs, R, S, new Vector3(1f, 0, -0.25f).normalized, (x, z) => sea - 0.25f, wallUv, 0f, cc);
            Emit(piece, name, gr);

            var subs = new List<List<int>>();
            for (int s = 0; s < rm.subMeshCount; s++)
            {
                var tri = rm.GetTriangles(s).ToList();
                if (s == rSub) tri.RemoveRange(rt, 3);
                subs.Add(tri);
            }
            Commit(r, rm, subs, "_norevetment");
            Log.Add("cove south edge: dropped revetment triangle " + rockA.ToString("F2") + " " + R.ToString("F2") + " " + rockC.ToString("F2")
                + " from " + AssetDatabase.GetAssetPath(rm) + "; paved corner " + Q.ToString("F2") + " " + R.ToString("F2") + " " + S.ToString("F2"));
        }

        /// <summary>Issue 5: the rubble breakwater south of the marina (gravel top at 1.2 m, rock faces down to -5 m) ends at
        /// the promenade (0.15..0.3 m) with no end: from the promenade its top and north face read as one big white sheet
        /// sloping into the sea, with water visible underneath. Close the root with a rock end face on its own four
        /// corner vertices; the breakwater's size and placement stay as they are.</summary>
        static void CapBreakwaterRoot()
        {
            const string name = "Ground breakwater end cap";
            if (town.Find(name)) { Log.Add("breakwater: already applied"); return; }
            if (SidneySeaAreas.InSea(SidneySeaAreas.Load(SidneyTownBuilder.LoadLayout()), new Vector3(-15.07f, 1.2f, 136f))) { Log.Add("breakwater: skipped, the breakwater is gone (open water, sidney_layout.json \"sea\")"); return; }
            var g = ChunkFilter("Ground_-1_1"); var gr = g ? g.GetComponent<MeshRenderer>() : null;
            if (!gr || !SidneyMeshRepair.CanRead(g.sharedMesh)) { Log.Add("breakwater: skipped, Ground_-1_1 missing"); return; }
            Mesh gm = g.sharedMesh; var gw = WorldVerts(g); var rock = SubsOf(gr, "M_Rock");
            var T1 = new Vector3(-15.07f, 1.2f, 136f); var T2 = new Vector3(-14.93f, 1.2f, 140f);
            var B1 = new Vector3(-15.33f, -5f, 129.01f); var B2 = new Vector3(-14.67f, -5f, 146.99f);
            if (!FindTriangle(gm, gw, rock, B1, T1, new Vector3(-8.96f, 1.2f, 135.78f), out _, out _) ||
                !FindTriangle(gm, gw, rock, T2, B2, new Vector3(-8.56f, -5f, 146.77f), out int nSub, out int nt))
            { Log.Add("breakwater: root rock faces not found at x -15; skipped"); return; }
            var tri = gm.GetTriangles(nSub); var uv = gm.uv;
            float density = 0.25f;
            if (uv.Length == gm.vertexCount)
            {
                int a = tri[nt], b = tri[nt + 1], c = tri[nt + 2];
                density = ((uv[b] - uv[a]).magnitude / (gw[b] - gw[a]).magnitude + (uv[c] - uv[a]).magnitude / (gw[c] - gw[a]).magnitude
                    + (uv[c] - uv[b]).magnitude / (gw[c] - gw[b]).magnitude) / 3f;
            }
            var piece = new Piece();
            int s = piece.Sub(gr.sharedMaterials[nSub]); var col = ColorOf(gm, tri[nt]);
            piece.zw = ZwOf(gm, tri[nt]);
            Func<Vector3, Vector2> map = q => new Vector2(q.z, q.y) * density;
            piece.Tri(s, T1, T2, B2, Vector3.left, map, col);
            piece.Tri(s, T1, B2, B1, Vector3.left, map, col);
            Emit(piece, name, gr);
            Log.Add("breakwater: end face " + T1.ToString("F2") + " " + T2.ToString("F2") + " " + B2.ToString("F2") + " " + B1.ToString("F2"));
        }
    }
}
