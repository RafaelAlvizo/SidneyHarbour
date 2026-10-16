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
            SealArchitecture();
            SidneyRoundaboutPolish.Apply(SidneyTownBuilder.Root);
            Physics.SyncTransforms();
            SettleProps(gameRoot);
            Directory.CreateDirectory("Reports/Sidney");
            File.WriteAllLines("Reports/Sidney/placement-audit.txt", Log);
            AssetDatabase.SaveAssets();
        }

        static void SealArchitecture()
        {
            // The original bandshell, seawalls and several rail panels are open sheets.
            // Their back surfaces need their own lighting and shadows, not alpha blending.
            var cache = new Dictionary<Material, Material>();
            int count = 0;
            foreach (var r in SidneyTownBuilder.Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!r.name.StartsWith("Buildings_") && !r.name.StartsWith("Details") && !r.name.StartsWith("Ground_")) continue;
                var mats = r.sharedMaterials; bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var src = mats[i];
                    if (!src || !src.shader || src.shader.name != "Sidney/Lit" || !src.HasProperty("_Cull")) continue;
                    if (!cache.TryGetValue(src, out var solid))
                    {
                        string path = Folder + "/" + src.name + "_Solid.mat";
                        solid = AssetDatabase.LoadAssetAtPath<Material>(path);
                        if (!solid) { solid = new Material(src); AssetDatabase.CreateAsset(solid, path); }
                        else solid.CopyPropertiesFromMaterial(src);
                        solid.SetFloat("_Cull", 0);
                        solid.doubleSidedGI = true;
                        EditorUtility.SetDirty(solid);
                        cache[src] = solid;
                    }
                    mats[i] = solid; changed = true;
                }
                if (!changed) continue;
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.TwoSided;
                count++;
            }
            Log.Add("Solid architectural surfaces: " + count + " renderers, " + cache.Count + " opaque materials; front/back lighting and shadows enabled.");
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
