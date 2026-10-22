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
    }
}
