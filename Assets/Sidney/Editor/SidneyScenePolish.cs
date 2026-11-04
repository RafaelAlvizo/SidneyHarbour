using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>Final, repeatable surface/placement pass, before navigation and map baking.</summary>
    public static class SidneyScenePolish
    {
        public static readonly List<string> Log = new List<string>();
        const string Folder = "Assets/Sidney/Town/Generated/ScenePolish";
        static readonly string[] FloorProps = { "bench", "picnic", "a_board", "bin", "planter", "flowerbed", "shrub", "hedge", "sidney_lamp", "mailbox", "tree_", "park_tree", "garden_tree", "street_tree", "furn_garden_bench", "furn_birdbath", "noticeboard" };
        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));

        public static bool IsGround(Collider c)
        {
            if (!(c is MeshCollider)) return false;
            string n = c.name;
            return n.StartsWith("Ground", StringComparison.Ordinal) || n.StartsWith("Surface", StringComparison.Ordinal) || n.StartsWith("Land", StringComparison.Ordinal);
        }

        public static void Run(Transform gameRoot)
        {
            Log.Clear();
            Directory.CreateDirectory(Folder);
            RepairArchitecture();
            RepairKit();
            SidneyRoundaboutPolish.Apply(SidneyTownBuilder.Root);
            Physics.SyncTransforms();
            SettleProps(gameRoot);
            Log.AddRange(SidneyLandscaping.FixPlants());
            TagFoliage();
            Log.AddRange(SidneyMeshRepair.Log);
            Directory.CreateDirectory("Reports/Sidney");
            File.WriteAllLines("Reports/Sidney/placement-audit.txt", Log);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Update 2.0, replacing the old blanket "SealArchitecture" pass (every Sidney/Lit material on the old
        /// blocks, details and the whole terrain swapped for a Cull Off copy with two-sided shadows). The materials keep
        /// Cull Back; instead the geometry is repaired where it is actually wrong: open sheets of the old blocks and the
        /// waterfront details (bandshell, seawalls, rail panels, the edges the rebuild cut) get a back face of their own,
        /// and coincident duplicate faces (the boardwalks) are removed. The terrain gets no back faces.</summary>
        static void RepairArchitecture()
        {
            int meshes = 0, removed = 0, added = 0, open = 0;
            foreach (var mf in SidneyTownBuilder.Root.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = mf.name;
                bool ground = n.StartsWith("Ground_", StringComparison.Ordinal);
                if (!ground && !n.StartsWith("Buildings_", StringComparison.Ordinal) && !n.StartsWith("Details", StringComparison.Ordinal)) continue;
                var src = mf.sharedMesh; var mr = mf.GetComponent<MeshRenderer>();
                if (!src || !mr) continue;
                if (!SidneyMeshRepair.CanRead(src)) { Log.Add("REVIEW repair skipped, mesh not readable: " + n); continue; }
                var mats = mr.sharedMaterials;
                // back faces only for the opaque cozy surfaces; window glass, glazing and decals stay one-sided. On the
                // ground chunks only what can be seen from below gets them (boardwalk and pier decks, quay edges seen
                // from the water); the terrain, streets and beaches are only ever seen from above.
                Func<int, bool> lit = s => s < mats.Length && mats[s] && mats[s].shader && mats[s].shader.name == "Sidney/Lit" && !(ground && GroundSurface(mats[s].name));
                var fixedMesh = SidneyMeshRepair.Repair(src, true, lit, out var st, out int rem, out int add);
                open += st.openTris;
                if (!fixedMesh) continue;
                string at = AssetDatabase.GetAssetPath(src);
                if (at.StartsWith("Assets/Sidney/Town/Generated/", StringComparison.Ordinal) && at.EndsWith(".asset", StringComparison.Ordinal))
                {
                    // already a generated mesh of this build (the rebuild's cut blocks): repair it in place, not in a second copy
                    fixedMesh.name = src.name;
                    EditorUtility.CopySerialized(fixedMesh, src); UnityEngine.Object.DestroyImmediate(fixedMesh); fixedMesh = src;
                    EditorUtility.SetDirty(src);
                }
                else SidneyMeshRepair.Save(fixedMesh, SidneyMeshRepair.Folder + "/Town/" + SidneyMeshRepair.San(n) + ".asset");
                mf.sharedMesh = fixedMesh;
                // the sheets now stop the player and the camera from both sides, as they look (re-assigned so it re-cooks)
                foreach (var mc in mf.GetComponents<MeshCollider>()) if (mc.sharedMesh == src) { mc.sharedMesh = null; mc.sharedMesh = fixedMesh; }
                if (mr.shadowCastingMode == ShadowCastingMode.TwoSided) mr.shadowCastingMode = ShadowCastingMode.On;
                meshes++; removed += rem; added += add;
                if (rem > 0 || add > 0) Log.Add("repaired " + n + ": " + st + " -> removed " + rem + " duplicate faces, added " + add + " back faces");
            }
            Log.Add("Architecture repair: " + meshes + " meshes; " + removed + " coincident duplicates removed; " + added + " back faces added to open sheets (" + open + " open-sheet triangles seen); materials keep Cull Back.");
        }

        static readonly string[] GroundSurfaces = { "Grass", "Terrain", "Asphalt", "Street", "Pavers", "Cobble", "Gravel", "Sand", "Forest", "Rock", "RoadPaint" };
        /// <summary>Terrain, street and beach surfaces: one-sided, seen from above only.</summary>
        static bool GroundSurface(string material) => GroundSurfaces.Any(g => material.Contains(g));

        /// <summary>The kit's balcony glass: M_GlassClear with Cull Back. make_buildings.py builds every kit pane as a
        /// back-to-back quad pair, so with the shared material's Cull Off each pane drew twice (double opacity, and the two
        /// copies swapped sorting order from frame to frame). Only kit renderers use this copy: cars, lamps and the old
        /// town's single-sided panes keep the shared, two-sided M_GlassClear.</summary>
        public const string KitGlassPath = SidneyMeshRepair.Folder + "/M_GlassClear_Kit.mat";
        static Material KitGlass(Material shared)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(KitGlassPath);
            if (!m) { Directory.CreateDirectory(SidneyMeshRepair.Folder); m = new Material(shared) { name = "M_GlassClear_Kit" }; AssetDatabase.CreateAsset(m, KitGlassPath); }
            else { m.shader = shared.shader; m.CopyPropertiesFromMaterial(shared); }      // follows the palette rebuilt each town build
            m.enableInstancing = shared.enableInstancing;
            m.SetFloat("_Cull", (float)CullMode.Back);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Kit buildings: coincident duplicate faces (cozy_house_1's timber) are removed from a shared repaired
        /// copy, and the balcony glass (back-to-back quad pairs) draws each pane once from each side.</summary>
        /// <param name="root">Only the kit buildings under this (a venue swapped into the saved scene); null = the whole town.</param>
        internal static void RepairKit(Transform root = null)
        {
            var fixedMeshes = new Dictionary<Mesh, Mesh>(); int instances = 0, glassSlots = 0;
            var shared = AssetDatabase.LoadAssetAtPath<Material>(SidneyMaterials.Folder + "/M_GlassClear.mat");
            // the shared glass must stay two-sided (cars, lamps and the old town's panes are single quads); a material
            // saved while the shader was being changed could carry Cull Back
            if (shared && shared.HasProperty("_Cull") && shared.GetFloat("_Cull") != (float)CullMode.Off) { shared.SetFloat("_Cull", (float)CullMode.Off); EditorUtility.SetDirty(shared); }
            var kitGlass = shared && shared.HasProperty("_Cull") ? KitGlass(shared) : null;
            foreach (var mf in (root ? root : SidneyTownBuilder.Root).GetComponentsInChildren<MeshFilter>(true))
            {
                if (!SidneyRebuild.InKit(mf.transform)) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr && kitGlass)
                {
                    var mats = mr.sharedMaterials; bool swap = false;
                    for (int i = 0; i < mats.Length; i++) if (mats[i] == shared) { mats[i] = kitGlass; swap = true; glassSlots++; }
                    if (swap) mr.sharedMaterials = mats;
                }
                var src = mf.sharedMesh; if (!src || !SidneyMeshRepair.CanRead(src)) continue;
                if (!fixedMeshes.TryGetValue(src, out var fixedMesh))
                {
                    fixedMesh = SidneyMeshRepair.Repair(src, true, null, out var st, out int rem, out _);
                    if (fixedMesh)
                    {
                        SidneyMeshRepair.Save(fixedMesh, SidneyMeshRepair.Folder + "/Kit/" + SidneyMeshRepair.San(src.name) + ".asset");
                        Log.Add("kit " + src.name + ": removed " + rem + " coincident duplicate faces (" + st + ")");
                    }
                    fixedMeshes[src] = fixedMesh;
                }
                if (!fixedMesh) continue;
                mf.sharedMesh = fixedMesh; instances++;
            }
            Log.Add("Kit repair: " + fixedMeshes.Values.Count(m => m) + " meshes de-duplicated on " + instances + " instances; balcony glass " +
                (kitGlass ? "one-sided on " + glassSlots + " renderers" : "unchanged (M_GlassClear or its _Cull missing)") + ".");
        }

        static readonly string[] FoliageNames = { "tree_", "street_tree", "garden_tree", "park_tree", "wild_tree", "shrub", "hedge" };
        /// <summary>Marks every tree, shrub and hedge in the town (props, garden dressing, roof gardens) for the camera's
        /// foliage fade. Runs last, after everything that places plants.</summary>
        static void TagFoliage()
        {
            int tagged = 0, renderers = 0;
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!FoliageNames.Any(f => t.name.StartsWith(f, StringComparison.Ordinal))) continue;
                // the outermost plant root only, and never the distant scenery the camera cannot reach (skyline, islands)
                bool nested = false;
                for (var p = t.parent; p && !nested; p = p.parent) nested = FoliageNames.Any(f => p.name.StartsWith(f, StringComparison.Ordinal)) || p.name == "Beyond the edge" || p.name == "Mountains";
                if (nested) continue;
                var f2 = SidFoliage.Tag(t.gameObject);
                if (f2) { tagged++; renderers += f2.Renderers.Length; }
            }
            Log.Add("Foliage markers: " + tagged + " trees, shrubs and hedges (" + renderers + " renderers); buildings, planters and lamp baskets are never faded.");
        }

        static bool Support(Vector3 at, out float y)
        {
            y = float.NegativeInfinity;
            foreach (var hit in Physics.RaycastAll(new Vector3(at.x, 40, at.z), Vector3.down, 100, GroundMask, QueryTriggerInteraction.Ignore))
                if (IsGround(hit.collider) && hit.normal.y > 0.65f) y = Mathf.Max(y, hit.point.y);
            return !float.IsNegativeInfinity(y);
        }

        static Bounds BoundsOf(Transform t)
        {
            var renderers = t.GetComponentsInChildren<MeshRenderer>(true);
            var bounds = new Bounds(t.position, Vector3.zero);
            bool first = true;
            foreach (var r in renderers)
            {
                if (r.GetComponent<TextMesh>()) continue;
                if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds);
            }
            return bounds;
        }

        static void SettleProps(Transform gameRoot)
        {
            var roots = new[] { SidneyTownBuilder.PropsRoot, SidneyTownBuilder.PropsRoot.Find("Lamps"), gameRoot.Find("Garden dressing") };
            var props = roots.Where(r => r).SelectMany(r => r.Cast<Transform>()).Where(t => FloorProps.Any(p => t.name.StartsWith(p, StringComparison.Ordinal))).Distinct().ToList();
            var doors = UnityEngine.Object.FindObjectsByType<SidInteractable>().Where(i => i.kind == SidKind.Door).Select(i => i.transform.position).ToArray();
            var probeObject = new GameObject("Placement probe");
            var probe = probeObject.AddComponent<BoxCollider>(); probe.isTrigger = true;
            int settled = 0, moved = 0, checkedCount = 0, unresolved = 0;
            foreach (var t in props)
            {
                var b = BoundsOf(t);
                if (b.size.sqrMagnitude < 0.01f || t.position.y > 3 || SidneySurface.InIsland(t.position)) continue;
                bool plant = t.name.Contains("tree") || t.name.StartsWith("shrub") || t.name.StartsWith("hedge");
                // Canopy overhang is intentional. Test trunk/feet clearance, not the crown.
                var ext = plant ? new Vector3(0.25f, 0.45f, 0.25f) : new Vector3(Mathf.Clamp(b.extents.x * 0.8f, 0.12f, 1.8f), 0.35f, Mathf.Clamp(b.extents.z * 0.8f, 0.12f, 1.8f));
                var original = t.position;
                var horizontalOffset = b.center - original; horizontalOffset.y = 0;
                bool Valid(Vector3 p, out float y)
                {
                    y = 0;
                    if (!Support(p, out y) || y < -0.5f || Mathf.Abs(y - original.y) > 3) return false;
                    var center = p + horizontalOffset;
                    foreach (var off in new[] { Vector3.zero, new Vector3(ext.x, 0, ext.z), new Vector3(-ext.x, 0, ext.z), new Vector3(ext.x, 0, -ext.z), new Vector3(-ext.x, 0, -ext.z) })
                    {
                        var q = center + off;
                        if (SidneySurface.IsRoad(q) || SidneySurface.InIsland(q) || !Support(q, out float sy) || Mathf.Abs(sy - y) > 0.24f) return false;
                    }
                    float surfaceY = y;
                    if (doors.Any(d => Mathf.Abs(d.y - surfaceY) < 2 && new Vector2(d.x - center.x, d.z - center.z).magnitude < Mathf.Max(ext.x, ext.z) + 0.8f)) return false;
                    center.y = y + ext.y + 0.15f;
                    probe.size = ext * 2;
                    foreach (var c in Physics.OverlapBox(center, ext, Quaternion.identity, GroundMask, QueryTriggerInteraction.Ignore))
                    {
                        if (c.transform.IsChildOf(t) || IsGround(c) || c.GetComponentInParent<SidNPC>() || c.GetComponentInParent<SidWalker>() || c.GetComponentInParent<SidPlayer>()) continue;
                        if (Physics.ComputePenetration(probe, center, Quaternion.identity, c, c.transform.position, c.transform.rotation, out _, out float depth) && depth > 0.06f) return false;
                    }
                    return true;
                }
                checkedCount++;
                float supportY;
                bool valid = Valid(original, out supportY);
                Vector3 target = original;
                if (!valid)
                {
                    for (float radius = 0.5f; radius <= 8 && !valid; radius += 0.5f)
                        for (int k = 0; k < 16 && !valid; k++)
                        {
                            var q = original + Quaternion.Euler(0, k * 22.5f, 0) * Vector3.forward * radius;
                            if (Valid(q, out supportY)) { target = q; valid = true; }
                        }
                    if (valid) moved++;
                }
                if (!valid)
                {
                    unresolved++;
                    Log.Add("REVIEW " + t.name + " at " + original.ToString("F2") + ": no clear, level nearby support; retained for review.");
                    continue;
                }
                // A few organic meshes have roots below their origin; preserve that small inset.
                float baseOffset = b.min.y - original.y;
                target.y = supportY - (plant ? Mathf.Max(0, baseOffset) : baseOffset);
                if (Mathf.Abs(target.y - original.y) > 0.015f) settled++;
                t.position = target;
                Physics.SyncTransforms();
            }
            UnityEngine.Object.DestroyImmediate(probeObject);
            Log.Insert(1, "Placement checked " + checkedCount + "; grounded " + settled + "; moved clear of roads/doors/solids " + moved + "; review " + unresolved + ".");
        }
    }
}
