using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>v0.7 "Storybook" town pass:
    /// · replaces the old mixed-style houses, downtown facades and waterfront blocks with the new cozy
    ///   building kit (Town/Cozy, metadata in Resources/sidney_buildings_meta.json) on the same footprints —
    ///   the old geometry is cut out of the merged chunk meshes, shop interiors are left alone;
    /// · tidies street furniture: nothing stands on a road, benches face something worth looking at.</summary>
    public static class SidneyRebuild
    {
        const string CozyDir = "Assets/Sidney/Town/Cozy/";
        public static List<string> Log = new List<string>();
        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));

        class Meta { public string id, kind; public float w, d, h, porch; public int floors; }
        class Lot { public Vector3 c, s; public float yaw; public string want; public Rect cut; public float frontPad; }

        static List<Meta> LoadMeta()
        {
            var list = new List<Meta>();
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_buildings_meta.json");
            if (!ta) { Log.Add("buildings meta missing: old buildings kept"); return list; }
            var d = (Dictionary<string, object>)SidneyJson.Parse(ta.text);
            foreach (var kv in d)
            {
                var m = (Dictionary<string, object>)kv.Value;
                if (!AssetDatabase.LoadAssetAtPath<GameObject>(CozyDir + kv.Key + ".fbx")) continue;
                list.Add(new Meta { id = kv.Key, kind = m.S("kind"), w = m.F("w"), d = m.F("d"), h = m.F("h"), porch = m.F("porch"), floors = m.Has("floors") ? m.I("floors") : 2 });
            }
            return list;
        }

        static Vector3 Fwd(float yaw) => Quaternion.Euler(0, yaw, 0) * Vector3.forward;

        // ------------------------------------------------------------ buildings
        public static void Buildings(Transform townRoot, Transform parent)
        {
            Log.Clear();
            var metas = LoadMeta();
            if (metas.Count == 0) return;
            var layout = SidneyTownBuilder.Layout;
            // shop interiors (kept): their rooms must never be cut
            var shops = layout.L("pois").Cast<Dictionary<string, object>>().Where(p => p.S("kind") == "shop" && p.Has("inside") && p.Has("size"))
                .Select(p => { var sz = p.L("size"); return (c: p.V3("inside"), w: (float)(double)sz[0] + 0.7f, d: (float)(double)sz[1] + 0.7f, yaw: p.F("yaw")); }).ToList();
            bool InShop(Vector3 p) => shops.Any(s => { var l = Quaternion.Euler(0, -s.yaw, 0) * (p - s.c); return Mathf.Abs(l.x) < s.w / 2 && Mathf.Abs(l.z) < s.d / 2; });
            // which old buildings to replace
            var lots = new List<Lot>();
            foreach (var o in layout.L("colliders"))
            {
                var c = o as Dictionary<string, object>; if (c == null || c.S("kind", "solid") != "solid" || !c.Has("c")) continue;
                var ctr = c.V3("c"); var s = c.V3("s"); float yaw = c.F("yaw");
                if (s.y < 3.5f || s.x * s.z < 40) continue;
                string want = null; float front = 0.6f;
                if (Mathf.Abs(ctr.z) > 85 && ctr.x < -46 && s.x < 13.5f && s.z < 13.5f) { want = "house"; front = 3.4f; }
                else if (Mathf.Abs(ctr.z) < 30 && ctr.x < -34) { want = s.y > 12 || s.x > 20 ? "apartment" : "shoprow"; front = 2.4f; }
                else if (Mathf.Abs(ctr.x + 37) < 2 && s.x > 25) { want = "apartment"; front = 2.4f; }
                else if (Mathf.Abs(ctr.x + 1) < 2 && Mathf.Abs(ctr.z - 100) < 2) { want = "apartment"; front = 2.4f; }
                if (want == null || InShop(ctr)) continue;
                lots.Add(new Lot { c = ctr, s = s, yaw = yaw, want = want, frontPad = front });
            }
            // cut their old geometry out of the merged Buildings_ chunk meshes
            bool InCut(Vector3 p)
            {
                foreach (var l in lots)
                {
                    var q = Quaternion.Euler(0, -l.yaw, 0) * (p - l.c);
                    if (Mathf.Abs(q.x) < l.s.x / 2 + 0.6f && q.z > -l.s.z / 2 - 0.6f && q.z < l.s.z / 2 + l.frontPad) return !InShop(p);
                }
                return false;
            }
            // quality pass: a triangle was judged by its centroid alone, so large old roof planes (60-90 m2 at
            // y 9-11 m, downtown) whose centre fell just outside a lot were kept whole and cut through the new
            // kit buildings. Triangles that reach into a lot are now clipped to it and only their outside part kept.
            Lot LotAt(Vector3 p)
            {
                foreach (var l in lots)
                {
                    var q = Quaternion.Euler(0, -l.yaw, 0) * (p - l.c);
                    if (Mathf.Abs(q.x) < l.s.x / 2 + 0.6f && q.z > -l.s.z / 2 - 0.6f && q.z < l.s.z / 2 + l.frontPad && !InShop(p)) return l;
                }
                return null;
            }
            int cutTris = 0, keptTris = 0, clippedTris = 0;
            Directory.CreateDirectory("Assets/Sidney/Town/Generated/Cut");
            foreach (var mf in townRoot.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name.StartsWith("Buildings_")))
            {
                var src = mf.sharedMesh; if (!src) continue;
                if (!src.isReadable) { Log.Add("not readable: " + src.name); continue; }
                var verts = src.vertices; var l2w = mf.transform.localToWorldMatrix; var w2l = l2w.inverse;
                var dst = UnityEngine.Object.Instantiate(src); dst.name = src.name + "_cut";
                var clip = new Clipper(src, InShop);
                var subs = new List<List<int>>();
                for (int sm = 0; sm < src.subMeshCount; sm++)
                {
                    var tri = src.GetTriangles(sm); var keep = new List<int>(tri.Length);
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        var cen = l2w.MultiplyPoint3x4((verts[tri[t]] + verts[tri[t + 1]] + verts[tri[t + 2]]) / 3f);
                        if (InCut(cen)) { cutTris++; continue; }
                        Lot into = null;
                        for (int k = 0; k < 3 && into == null; k++) into = LotAt(l2w.MultiplyPoint3x4(verts[tri[t + k]]));
                        if (into != null && clip.KeepOutside(tri[t], tri[t + 1], tri[t + 2], into, l2w, w2l, keep)) { clippedTris++; continue; }
                        keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]); keptTris++;
                    }
                    subs.Add(keep);
                }
                clip.Apply(dst);
                for (int sm = 0; sm < subs.Count; sm++) dst.SetTriangles(subs[sm], sm);
                dst.RecalculateBounds();
                string path = "Assets/Sidney/Town/Generated/Cut/" + dst.name + ".asset";
                AssetDatabase.DeleteAsset(path); AssetDatabase.CreateAsset(dst, path);
                mf.sharedMesh = dst;
            }
            // their collision boxes (and front steps) go too — the new buildings bring their own
            int colRemoved = 0;
            foreach (Transform t in SidneyTownBuilder.CollidersRoot.Cast<Transform>().ToList())
            {
                if (!t.name.StartsWith("Collider solid") && !t.name.StartsWith("Collider step")) continue;
                var p = t.position;
                foreach (var l in lots)
                {
                    var q = Quaternion.Euler(0, -l.yaw, 0) * (p - l.c);
                    if (Mathf.Abs(q.x) < l.s.x / 2 + 0.5f && q.z > -l.s.z / 2 - 0.5f && q.z < l.s.z / 2 + l.frontPad && !InShop(p)) { UnityEngine.Object.DestroyImmediate(t.gameObject); colRemoved++; break; }
                }
            }
            // place the new kit, best fit per footprint, never the same design twice in a row
            var recent = new Queue<string>(); int placed = 0;
            var rng = new System.Random(717);
            foreach (var l in lots.OrderBy(l => Mathf.Round(l.c.z / 30)).ThenBy(l => l.c.x))
            {
                var pool = metas.Where(m => l.want == "house" ? m.kind == "house" || m.kind == "cottage" : l.want == "apartment" ? m.kind == "apartment" : m.kind == "shoprow" || m.kind == "shop").ToList();
                if (pool.Count == 0) pool = metas.Where(m => m.kind != "far").ToList();
                if (pool.Count == 0) continue;
                float W = l.s.x, D = l.s.z;
                bool tall = l.s.y > 6.5f;
                var best = pool.OrderBy(m => Mathf.Abs(m.w - W) / W + Mathf.Abs(m.d - D) / D * 0.7f + (recent.Contains(m.id) ? 0.6f : 0) + (l.want == "house" && tall != (m.floors >= 2) ? 0.35f : 0) + (float)rng.NextDouble() * 0.15f).First();
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CozyDir + best.id + ".fbx");
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.transform.SetParent(parent); go.name = best.id;
                float sx = Mathf.Clamp(W / best.w, 0.82f, 1.18f), sz = Mathf.Clamp(D / best.d, 0.82f, 1.18f);
                var fwd = Fwd(l.yaw);
                var front = l.c + fwd * (D / 2);
                float gy = 0.15f;
                if (Physics.Raycast(new Vector3(front.x, 40, front.z) - fwd * 1.5f, Vector3.down, out var hit, 80, GroundMask, QueryTriggerInteraction.Ignore) && hit.collider is MeshCollider) gy = hit.point.y;
                go.transform.position = new Vector3(front.x, gy, front.z);
                go.transform.rotation = Quaternion.Euler(0, l.yaw, 0);
                go.transform.localScale = new Vector3(sx, (sx + sz) / 2, sz);
                var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, best.h / 2, -best.d / 2); col.size = new Vector3(best.w, best.h, best.d);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
                recent.Enqueue(best.id); if (recent.Count > 3) recent.Dequeue();
                placed++;
            }
            Log.Add("replaced old buildings: " + placed + "/" + lots.Count + " (cut " + cutTris + " tris, clipped " + clippedTris + " at lot edges, kept " + keptTris + ", colliders removed " + colRemoved + ")");
        }

        // ------------------------------------------------------------ street furniture
        static readonly string[] Furniture = { "bench", "furn_garden_bench", "furn_bench", "picnic", "a_board", "bin", "planter", "flowerbed", "street_tree", "park_tree", "garden_tree",
                                               "shrub", "hedge", "sidney_lamp", "boulder", "driftwood", "life_ring", "mailbox", "tree_", "furn_birdbath", "noticeboard", "flagpole" };

        /// <summary>Nothing stands on a road (it's moved to the nearest pavement, or removed), and every
        /// bench faces the sea, the street, or the open middle of its garden — never a wall.</summary>
        public static void StreetFurniture(params Transform[] roots)
        {
            var shore = SidneyTownBuilder.Layout.L("shore").Select(p => SidneyJson.ToV2((List<object>)p)).ToList();
            Vector2 NearestShore(Vector2 q)
            {
                Vector2 best = q; float bd = float.MaxValue;
                for (int i = 0; i + 1 < shore.Count; i++)
                {
                    var a = shore[i]; var b = shore[i + 1]; var ab = b - a;
                    float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                    var p = a + ab * t; float d = (p - q).sqrMagnitude; if (d < bd) { bd = d; best = p; }
                }
                return best;
            }
            int moved = 0, removed = 0, turned = 0;
            foreach (var root in roots)
            {
                if (!root) continue;
                foreach (Transform t in root.Cast<Transform>().ToList())
                {
                    if (!Furniture.Any(f => t.name.StartsWith(f))) continue;
                    var p = t.position;
                    // the roundabout island keeps its clock and flowers (on top of the new mound)
                    if (SidneySurface.InIsland(p)) { if (t.name.StartsWith("heritage") || t.name.StartsWith("flowerbed")) { p.y = 0.7f; t.position = p; } else { UnityEngine.Object.DestroyImmediate(t.gameObject); removed++; } continue; }
                    if (SidneySurface.IsRoad(p))
                    {
                        if (!MoveOffRoad(t)) { UnityEngine.Object.DestroyImmediate(t.gameObject); removed++; continue; }
                        moved++;
                    }
                    bool bench = t.name.StartsWith("bench") || t.name.StartsWith("furn_garden_bench") || t.name.StartsWith("furn_bench");
                    if (!bench) continue;
                    // which way should it look?
                    p = t.position; var q2 = new Vector2(p.x, p.z);
                    Vector3 look;
                    var sp = NearestShore(q2);
                    if (p.x > -48 && (sp - q2).magnitude < 34) look = new Vector3(sp.x - q2.x, 0, sp.y - q2.y);               // the sea
                    else if (RoadDirection(p, 9f, out var toRoad)) look = toRoad;                                              // the street
                    else look = OpenDirection(p);                                                                              // the garden
                    if (look.sqrMagnitude < 0.01f) continue;
                    // seat facing: the street bench model sits facing its local -Z, the garden benches +Z
                    float yaw = Quaternion.LookRotation(look.normalized).eulerAngles.y + (t.name.StartsWith("bench") ? 180 : 0);
                    yaw = Mathf.Round(yaw / 15f) * 15f;
                    // never sit facing a wall or a hedge an arm's length away: turn round if the view is blocked
                    bool streetBench = t.name.StartsWith("bench");
                    Vector3 Facing(float y) => Quaternion.Euler(0, y, 0) * (streetBench ? Vector3.back : Vector3.forward);
                    if (FrontBlocked(t.position, Facing(yaw)) && !FrontBlocked(t.position, Facing(yaw + 180))) yaw += 180;
                    if (Mathf.Abs(Mathf.DeltaAngle(t.eulerAngles.y, yaw)) > 5) { t.rotation = Quaternion.Euler(0, yaw, 0); turned++; }
                    // a bench mustn't end up inside something
                    Physics.SyncTransforms();
                    if (Blocked(t))
                    { UnityEngine.Object.DestroyImmediate(t.gameObject); removed++; }
                }
            }
            Log.Add("street furniture: moved off roads " + moved + ", removed " + removed + ", benches turned " + turned);
        }

        static bool FrontBlocked(Vector3 p, Vector3 dir)
        {
            foreach (var h in Physics.SphereCastAll(p + Vector3.up * 0.7f, 0.25f, dir, 1.6f, GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (h.collider is MeshCollider mc && (mc.name.StartsWith("Ground") || mc.name.StartsWith("Surface") || mc.name.StartsWith("Land"))) continue;
                if (h.distance < 0.5f) continue;                 // its own collider
                if (h.collider.GetComponentInParent<SidWalker>() || h.collider.GetComponentInParent<SidNPC>()) continue;
                return true;
            }
            return false;
        }

        /// <summary>Is the bench overlapping a building / wall (its own colliders and the ground don't count)?</summary>
        static bool Blocked(Transform t)
        {
            foreach (var c in Physics.OverlapBox(t.position + Vector3.up * 0.55f, new Vector3(0.85f, 0.35f, 0.25f), t.rotation, GroundMask, QueryTriggerInteraction.Ignore))
            {
                if (c.transform.IsChildOf(t) || c is MeshCollider) continue;
                if (c.GetComponentInParent<SidWalker>() || c.GetComponentInParent<SidNPC>()) continue;
                return true;
            }
            return false;
        }

        static bool MoveOffRoad(Transform t)
        {
            var p = t.position;
            for (float r = 0.5f; r <= 6f; r += 0.5f)
                for (int k = 0; k < 16; k++)
                {
                    float a = k * Mathf.PI / 8;
                    var q = p + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
                    if (SidneySurface.IsRoad(q) || SidneySurface.InIsland(q)) continue;
                    // keep a little gap from the kerb
                    var q2 = q + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.6f;
                    if (SidneySurface.IsRoad(q2)) continue;
                    float top = SidneySurface.Top(q2);
                    t.position = new Vector3(q2.x, float.IsNaN(top) ? p.y : top, q2.z);
                    return true;
                }
            return false;
        }

        static bool RoadDirection(Vector3 p, float range, out Vector3 dir)
        {
            dir = Vector3.zero; float best = float.MaxValue;
            foreach (var d in new[] { Vector3.forward, Vector3.back, Vector3.right, Vector3.left })
                for (float r = 0.5f; r <= range; r += 0.25f)
                    if (SidneySurface.IsRoad(p + d * r)) { if (r < best) { best = r; dir = d; } break; }
            return best < float.MaxValue;
        }

        static Vector3 OpenDirection(Vector3 p)
        {
            Vector3 best = Vector3.zero; float far = -1;
            for (int k = 0; k < 8; k++)
            {
                var d = Quaternion.Euler(0, k * 45, 0) * Vector3.forward;
                float dist = Physics.SphereCast(p + Vector3.up * 0.8f, 0.3f, d, out var hit, 12f, GroundMask, QueryTriggerInteraction.Ignore) ? hit.distance : 12f;
                if (dist > far + 0.01f) { far = dist; best = d; }
            }
            return best;
        }
        /// <summary>Clips old chunk triangles against a replaced lot (Sutherland-Hodgman against its four sides,
        /// in the lot's own frame) and keeps the pieces outside it. New vertices interpolate every channel.</summary>
        sealed class Clipper
        {
            struct V { public Vector3 p, n; public Vector4 t; public Color c; public Vector4[] uv; }
            readonly Vector3[] pos, nrm; readonly Vector4[] tan; readonly Color[] col; readonly List<Vector4>[] uvs = new List<Vector4>[4];
            readonly List<V> added = new List<V>(); readonly int baseCount; readonly Func<Vector3, bool> inShop;
            public Clipper(Mesh m, Func<Vector3, bool> keepInside)
            {
                inShop = keepInside; pos = m.vertices; nrm = m.normals; tan = m.tangents; col = m.colors; baseCount = pos.Length;
                for (int i = 0; i < 4; i++) { var l = new List<Vector4>(); m.GetUVs(i, l); uvs[i] = l.Count == baseCount ? l : null; }
            }
            V Get(int i, Matrix4x4 l2w)
            {
                var v = new V { p = l2w.MultiplyPoint3x4(pos[i]), n = nrm.Length == baseCount ? nrm[i] : Vector3.up, t = tan.Length == baseCount ? tan[i] : new Vector4(1, 0, 0, 1),
                    c = col.Length == baseCount ? col[i] : Color.white, uv = new Vector4[4] };
                for (int k = 0; k < 4; k++) if (uvs[k] != null) v.uv[k] = uvs[k][i];
                return v;
            }
            static V Lerp(V a, V b, float f)
            {
                var v = new V { p = Vector3.Lerp(a.p, b.p, f), n = Vector3.Lerp(a.n, b.n, f).normalized, t = Vector4.Lerp(a.t, b.t, f), c = Color.Lerp(a.c, b.c, f), uv = new Vector4[4] };
                for (int k = 0; k < 4; k++) v.uv[k] = Vector4.Lerp(a.uv[k], b.uv[k], f);
                return v;
            }
            /// <summary>Emits the parts of triangle (a, b, c) outside <paramref name="lot"/> into <paramref name="keep"/>.</summary>
            public bool KeepOutside(int a, int b, int c, Lot lot, Matrix4x4 l2w, Matrix4x4 w2l, List<int> keep)
            {
                var rot = Quaternion.Euler(0, -lot.yaw, 0);
                float D(Vector3 p, int side)
                {
                    var q = rot * (p - lot.c);
                    switch (side)
                    {
                        case 0: return q.x - (lot.s.x / 2 + 0.6f);
                        case 1: return -q.x - (lot.s.x / 2 + 0.6f);
                        case 2: return -q.z - (lot.s.z / 2 + 0.6f);
                        default: return q.z - (lot.s.z / 2 + lot.frontPad);
                    }
                }
                var inside = new List<V> { Get(a, l2w), Get(b, l2w), Get(c, l2w) };
                for (int side = 0; side < 4 && inside.Count >= 3; side++)
                {
                    var keepIn = new List<V>(); var outPart = new List<V>();
                    for (int i = 0; i < inside.Count; i++)
                    {
                        var p = inside[i]; var q = inside[(i + 1) % inside.Count];
                        float dp = D(p.p, side), dq = D(q.p, side);
                        if (dp <= 0) keepIn.Add(p); else outPart.Add(p);
                        if ((dp <= 0) != (dq <= 0)) { var x = Lerp(p, q, dp / (dp - dq)); keepIn.Add(x); outPart.Add(x); }
                    }
                    Emit(outPart, w2l, keep);
                    inside = keepIn;
                }
                // what lies inside the lot goes, unless it belongs to a protected shop interior
                if (inside.Count >= 3)
                {
                    var cen = Vector3.zero; foreach (var v in inside) cen += v.p; cen /= inside.Count;
                    if (inShop(cen)) Emit(inside, w2l, keep);
                }
                return true;
            }
            void Emit(List<V> poly, Matrix4x4 w2l, List<int> keep)
            {
                for (int i = 1; i + 1 < poly.Count; i++)
                {
                    if (Vector3.Cross(poly[i].p - poly[0].p, poly[i + 1].p - poly[0].p).sqrMagnitude < 1e-10f) continue;
                    foreach (var v in new[] { poly[0], poly[i], poly[i + 1] }) { keep.Add(baseCount + added.Count); var w = v; w.p = w2l.MultiplyPoint3x4(v.p); added.Add(w); }
                }
            }
            public void Apply(Mesh dst)
            {
                if (added.Count == 0) return;
                if (baseCount + added.Count > 65535) dst.indexFormat = IndexFormat.UInt32;
                dst.SetVertices(pos.Concat(added.Select(v => v.p)).ToList());
                if (nrm.Length == baseCount) dst.SetNormals(nrm.Concat(added.Select(v => v.n)).ToList());
                if (tan.Length == baseCount) dst.SetTangents(tan.Concat(added.Select(v => v.t)).ToList());
                if (col.Length == baseCount) dst.SetColors(col.Concat(added.Select(v => v.c)).ToList());
                for (int k = 0; k < 4; k++) if (uvs[k] != null) dst.SetUVs(k, uvs[k].Concat(added.Select(v => v.uv[k])).ToList());
            }
        }
    }
}
