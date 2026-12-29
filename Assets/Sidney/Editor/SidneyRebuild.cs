using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using SidneyHarbor.Game;

namespace SidneyHarbor.EditorTools
{
    /// <summary>v0.7 "Storybook" town pass:
    /// · replaces the old mixed-style houses, downtown facades and waterfront blocks with the new cozy
    ///   building kit (Town/Cozy, metadata in Resources/sidney_buildings_meta.json) on the same footprints —
    ///   the old geometry is cut out of the merged chunk meshes, shop interiors are left alone;
    /// · tidies street furniture: nothing stands on a road, benches face something worth looking at.
    /// Update 2.0: old buildings that stay are never cut open (they are protected like the shop interiors, and a lot
    /// that overlaps one is not rebuilt); triangles reaching into a lot are clipped to it instead of being judged by
    /// their centre; each kit building is sized by its real mesh reach (roof overhang, balconies), not its wall width,
    /// so neighbours' eaves no longer run into each other, and a final pass separates any that still do (the cozy-town
    /// rows included); buildings stand on the ground at their corners (ground colliders only, never a prop).</summary>
    public static class SidneyRebuild
    {
        const string CozyDir = "Assets/Sidney/Town/Cozy/";
        public static List<string> Log = new List<string>();
        static readonly int GroundMask = ~((1 << 2) | (1 << 4) | (1 << 8));

        class Meta
        {
            public string id, kind; public float w, d, h, porch; public int floors; public Bounds ext; public bool named;
            public float[] drive;        // a garage's door: model x from, x to, and the z of its face (House 2), for the driveway
            public Vector2 door;         // the front door: model x, z of its face
        }
        class Lot
        {
            public Vector3 c, s; public float yaw; public string want; public float frontPad; public bool skip;
            public string kit;           // the layout names the kit for this lot ("kit": a named design such as House 1), instead of the best fit
            public bool venue;           // a named venue's lot: its old building is cut out, the venue's own producer builds there
            public bool open;            // "open": true: the old building is cut out and nothing is built — the lot stays open ground
            public bool decorative;      // "shopKit": the named kit is scenery only (no interior, no door, no shop): SidDecorativeFacade
            public Vector2? joins;       // "joins": [x, z]: a two-lot design (House 2) also takes the lot whose old building box is centred there
            public Lot join;             // ... that lot, resolved
            public bool joined;          // this lot is taken by its neighbour's two-lot design: cut out, nothing of its own is built
            public float eave;           // "eaveCut": the old building's eaves reach this much further out at the sides and back (InEave)
            public float airY;           // "eaveMinY": a venue's own lowest height for that cut (default AirY); a roof and fascia only, never a neighbour's shopfront
            public Rect box;             // world x/z bounds of the cut area (quick reject)
            public void Bound()
            {
                var r = Quaternion.Euler(0, yaw, 0); box = new Rect(c.x, c.z, 0, 0); bool first = true;
                foreach (var x in new[] { -s.x / 2 - 0.6f, s.x / 2 + 0.6f }) foreach (var z in new[] { -s.z / 2 - 0.6f, s.z / 2 + frontPad })
                {
                    var w = c + r * new Vector3(x, 0, z);
                    if (first) { box = Rect.MinMaxRect(w.x, w.z, w.x, w.z); first = false; }
                    else box = Rect.MinMaxRect(Mathf.Min(box.xMin, w.x), Mathf.Min(box.yMin, w.z), Mathf.Max(box.xMax, w.x), Mathf.Max(box.yMax, w.z));
                }
            }
        }
        /// <summary>A layout collider box (an old building that stays, or a lot) in the ground plane.</summary>
        struct Box
        {
            public Vector3 c, s; public float yaw;
            public Vector3 Local(Vector3 p) => Quaternion.Euler(0, -yaw, 0) * (p - c);
            public bool Contains2D(Vector3 p, float margin) { var q = Local(p); return Mathf.Abs(q.x) < s.x / 2 + margin && Mathf.Abs(q.z) < s.z / 2 + margin; }
            public float Top => c.y + s.y / 2;
        }

        static List<Meta> LoadMeta()
        {
            var list = new List<Meta>();
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_buildings_meta.json");
            if (!ta) { Log.Add("buildings meta missing: old buildings kept"); return list; }
            var d = (Dictionary<string, object>)SidneyJson.Parse(ta.text);
            foreach (var kv in d)
            {
                var m = (Dictionary<string, object>)kv.Value;
                // named venues (Harbor Arcade, Restaurant & Bar) are placed by their own producers, never picked for a lot
                if (m.TryGetValue("venue", out var venue) && venue is bool isVenue && isVenue) continue;
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CozyDir + kv.Key + ".fbx");
                if (!prefab) continue;
                var door0 = m.L("doors")?.FirstOrDefault() as List<object>;
                list.Add(new Meta { id = kv.Key, kind = m.S("kind"), w = m.F("w"), d = m.F("d"), h = m.F("h"), porch = m.F("porch"), floors = m.Has("floors") ? m.I("floors") : 2, ext = LocalExtent(prefab.transform),
                    named = m.TryGetValue("named", out var nm) && nm is bool isNamed && isNamed,
                    drive = m.Has("drive") ? m.L("drive").Select(Num).ToArray() : null,
                    door = door0 != null && door0.Count >= 2 ? new Vector2(Num(door0[0]), Num(door0[1])) : Vector2.zero });
            }
            return list;
        }

        static Vector3 Fwd(float yaw) => Quaternion.Euler(0, yaw, 0) * Vector3.forward;

        /// <summary>Old eaves that stick out past a lot's cut area (its box and 0.6 m round it) are cut with the lot when its
        /// layout entry gives "eaveCut" (metres further out at the sides and back): only what lies wholly in the air there
        /// (every corner at least AirY up, so no ground, path or fence), never the front.  Approved for Bevan Avenue 288's
        /// old rear fascia, which House 3 no longer hides (2026-11-12).</summary>
        const float AirY = 1.35f;
        static bool InEave(Lot l, Vector3 p)
        {
            if (l.eave <= 0 || p.y < (l.airY > 0 ? l.airY : AirY)) return false;
            var q = Quaternion.Euler(0, -l.yaw, 0) * (p - l.c);
            return Mathf.Abs(q.x) < l.s.x / 2 + 0.6f + l.eave && q.z > -l.s.z / 2 - 0.6f - l.eave && q.z < l.s.z / 2 + l.frontPad;
        }

        /// <summary>Under one of the kit-building parents?</summary>
        public static bool InKit(Transform t)
        {
            for (var p = t; p; p = p.parent) if (p.name == "Storybook buildings" || p.name == "Cozy buildings") return true;
            return false;
        }

        /// <summary>Everything a building's meshes reach, in its own unscaled frame (pivot: front wall centre, +z out).</summary>
        public static Bounds LocalExtent(Transform root)
        {
            var b = new Bounds(); bool first = true;
            var toRoot = Matrix4x4.TRS(root.position, root.rotation, Vector3.one).inverse;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                bool support = false;
                for (var p = mf.transform; p && p != root; p = p.parent)
                    if (p.name.StartsWith(SidHouseGrounding.SupportName, StringComparison.Ordinal) || p.name == SidHouseGrounding.ApproachName) { support = true; break; }
                if (support) continue;
                if (!mf.sharedMesh) continue;
                var mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) * 2 - 1, ((i >> 1) & 1) * 2 - 1, ((i >> 2) & 1) * 2 - 1));
                    var p = toRoot.MultiplyPoint3x4(mf.transform.TransformPoint(corner));
                    var unscaled = new Vector3(p.x / Mathf.Max(1e-4f, root.lossyScale.x), p.y / Mathf.Max(1e-4f, root.lossyScale.y), p.z / Mathf.Max(1e-4f, root.lossyScale.z));
                    if (first) { b = new Bounds(unscaled, Vector3.zero); first = false; } else b.Encapsulate(unscaled);
                }
            }
            return b;
        }

        /// <summary>The top of the ground (terrain, pavements, paths) at x/z: ground colliders only, never a prop, a bench or a roof.</summary>
        static float GroundAt(Vector3 p)
        {
            float best = float.NaN;
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, 40, p.z), Vector3.down, 80, GroundMask, QueryTriggerInteraction.Ignore))
                if (SidneyScenePolish.IsGround(h.collider) && h.normal.y > 0.5f && (float.IsNaN(best) || h.point.y > best)) best = h.point.y;
            return best;
        }

        /// <summary>How a full build reads the layout's old-building boxes: which become lots (the zoning bands; the data's
        /// "kit", "shopKit" and "open"; the named venues' lots), which old buildings stay, and which of their triangles a cut
        /// must leave.  Buildings acts on the whole plan; InstallBuildingsUpdate acts on its "open" and "shopKit" lots, so a
        /// saved scene and a rebuild treat every lot alike.</summary>
        class LotPlan
        {
            public readonly List<Lot> lots = new List<Lot>();
            public readonly List<Box> kept = new List<Box>();
            public List<Box> near = new List<Box>();
            public List<(Vector3 c, float w, float d, float yaw)> shops = new List<(Vector3 c, float w, float d, float yaw)>();
            public bool InShop(Vector3 p) => shops.Any(s => { var l = Quaternion.Euler(0, -s.yaw, 0) * (p - s.c); return Mathf.Abs(l.x) < s.w / 2 && Mathf.Abs(l.z) < s.d / 2; });
            /// <summary>The cut area of a lot: its footprint plus 0.6 m at the sides and back and the front pad (porch, steps).</summary>
            public static bool InLot(Lot l, Vector3 p, float side = 0.6f)
            {
                var q = Quaternion.Euler(0, -l.yaw, 0) * (p - l.c);
                return Mathf.Abs(q.x) < l.s.x / 2 + side && q.z > -l.s.z / 2 - side && q.z < l.s.z / 2 + l.frontPad;
            }
            /// <summary>A point that an old building which stays (or a kept shop interior) owns: a cut never takes it.</summary>
            public bool Protected(Vector3 p)
            {
                if (InShop(p)) return true;
                for (int i = 0; i < near.Count; i++) if (p.y < near[i].Top + 0.3f && near[i].Contains2D(p, 0.3f)) return true;
                return false;
            }
        }

        static LotPlan PlanLots(Dictionary<string, object> layout)
        {
            var plan = new LotPlan();
            // shop interiors (kept): their rooms must never be cut.  A shop the data hands to a named venue ("venue": its kit,
            // Morning Tide Coffee House in place of Beacon Bakery) is not kept: its old building is cut out like a lot's
            plan.shops = layout.L("pois").Cast<Dictionary<string, object>>().Where(p => p.S("kind") == "shop" && p.Has("inside") && p.Has("size") && !p.Has("venue"))
                .Select(p => { var sz = p.L("size"); return (c: p.V3("inside"), w: (float)(double)sz[0] + 0.7f, d: (float)(double)sz[1] + 0.7f, yaw: p.F("yaw")); }).ToList();
            bool InShop(Vector3 p) => plan.InShop(p);
            // which old buildings to replace, and which stay
            var lots = plan.lots; var kept = plan.kept;
            foreach (var o in layout.L("colliders"))
            {
                var c = o as Dictionary<string, object>; if (c == null || c.S("kind", "solid") != "solid" || !c.Has("c")) continue;
                var ctr = c.V3("c"); var s = c.V3("s"); float yaw = c.F("yaw");
                string want = null; float front = 0.6f;
                if (s.y >= 3.5f && s.x * s.z >= 40)
                {
                    if (Mathf.Abs(ctr.z) > 85 && ctr.x < -46 && s.x < 13.5f && s.z < 13.5f) { want = "house"; front = 3.4f; }
                    else if (Mathf.Abs(ctr.z) < 30 && ctr.x < -34) { want = s.y > 12 || s.x > 20 ? "apartment" : "shoprow"; front = 2.4f; }
                    else if (Mathf.Abs(ctr.x + 37) < 2 && s.x > 25) { want = "apartment"; front = 2.4f; }
                    else if (Mathf.Abs(ctr.x + 1) < 2 && Mathf.Abs(ctr.z - 100) < 2) { want = "apartment"; front = 2.4f; }
                }
                // Buildings Update 1.0: the data may say what becomes of an old building instead of leaving it to the zoning
                // bands above.  "open": true clears the lot and builds nothing; "shopKit" puts one named smaller storefront
                // there, as scenery only.  Either one makes the box a lot, so its old geometry is cut out of the chunk mesh
                // even where the bands would have kept it (the two merged old buildings off Oakville and by the park).
                bool open = c.TryGetValue("open", out var op) && op is bool isOpen && isOpen;
                string shopKit = c.Has("shopKit") ? c.S("shopKit") : null;
                if (open && shopKit != null) { Log.Add("REVIEW collider at " + ctr.ToString("F1") + " gives both \"open\" and \"shopKit\": \"open\" wins, no storefront built"); shopKit = null; }
                if (want == null && (open || shopKit != null && s.y >= 2.5f)) { want = open ? "open" : "shoprow"; front = 2.4f; }
                // "frontPad": how far in front of the box the lot's cut reaches (the Pier Hotel's entrance canopy, ticket 14J)
                if (c.Has("frontPad")) front = c.F("frontPad");
                if (want != null && !InShop(ctr)) lots.Add(new Lot { c = ctr, s = s, yaw = yaw, want = want, frontPad = front, joins = Joins(c),
                    kit = shopKit ?? (c.Has("kit") ? c.S("kit") : null), open = open, decorative = shopKit != null,
                    eave = c.Has("eaveCut") ? c.F("eaveCut") : 0, airY = c.F("eaveMinY") });
                else
                {
                    if (open || shopKit != null) Log.Add("REVIEW collider at " + ctr.ToString("F1") + " gives \"" + (open ? "open" : "shopKit") + "\" but is not a rebuilt lot (it is a shop interior, or under 2.5 m tall): nothing changed");
                    if (s.y >= 2.5f) kept.Add(new Box { c = ctr, s = s, yaw = yaw });
                }
            }
            lots.AddRange(VenueLots(layout));
            ResolveJoins(lots);
            bool InLot(Lot l, Vector3 p, float side = 0.6f) => LotPlan.InLot(l, p, side);
            // old pieces inside a rebuilt lot (not a shop) go with it; everything else that stands is protected
            kept.RemoveAll(k => !InShop(k.c) && lots.Any(l => InLot(l, k.c, 0.5f)));
            // a lot that runs deep into an old building that stays is not rebuilt: cutting it would open that building up
            // (the waterfront block at (-1, 100) ran 8.6 m into the one at (7, 112) and left it open). Shallow overlaps
            // (shared party walls, the shops' facade boxes) are fine: that building's triangles are protected below and
            // Separate narrows the kit off it.
            for (bool changed = true; changed;)
            {
                changed = false;
                foreach (var l in lots)
                {
                    if (l.skip || l.venue) continue;
                    var lotBox = Obb.Of(new Box { c = l.c, s = l.s, yaw = l.yaw });
                    float worst = 0; Vector3 into = default;
                    foreach (var k in kept)
                    {
                        if (k.s.y < 3.5f) continue;              // garden walls and fences, not buildings
                        float pen = lotBox.Penetration(Obb.Of(k), out _);
                        if (pen > worst) { worst = pen; into = k.c; }
                    }
                    if (worst <= 1.0f) continue;
                    l.skip = true; changed = true;
                    kept.Add(new Box { c = l.c, s = l.s, yaw = l.yaw });
                    Log.Add((l.open || l.decorative ? "REVIEW " : "") + "lot at " + l.c.ToString("F1") + " kept as it is: it runs " + worst.ToString("F1") + " m into the old building at " + into.ToString("F1") + ", which stays"
                        + (l.open ? " — the data asked for open ground here and it was NOT cleared" : l.decorative ? " — the data asked for storefront " + l.kit + " here and it was NOT built" : ""));
                }
            }
            lots.RemoveAll(l => l.skip);
            foreach (var l in lots) l.Bound();
            plan.near = kept.Where(k => lots.Any(l => (k.c - l.c).sqrMagnitude < 60 * 60)).ToList();
            return plan;
        }

        internal static void ClearOpenLots(Transform town, Rect area)
        {
            var plan = PlanLots(SidneyTownBuilder.Layout);
            var lots = plan.lots.Where(l => l.open && area.Contains(new Vector2(l.c.x, l.c.z))).ToList();
            CutUpdateLots(town, lots, plan, true);
            foreach (Transform t in town.Find("Colliders").Cast<Transform>().Where(t =>
                (t.name == "Collider solid" || t.name == "Collider step") &&
                lots.Any(l => LotPlan.InLot(l, t.position)) && !plan.InShop(t.position)).ToArray())
                UnityEngine.Object.DestroyImmediate(t.gameObject);
        }

        // ------------------------------------------------------------ buildings
        public static void Buildings(Transform townRoot, Transform parent)
        {
            Log.Clear(); SidneyMeshRepair.BeginRun();
            var metas = LoadMeta();
            if (metas.Count == 0) return;
            var layout = SidneyTownBuilder.Layout;
            var plan = PlanLots(layout);
            var lots = plan.lots; var kept = plan.kept;
            bool InShop(Vector3 p) => plan.InShop(p);
            bool InLot(Lot l, Vector3 p, float side = 0.6f) => LotPlan.InLot(l, p, side);
            bool Protected(Vector3 p) => plan.Protected(p);
            // ---- cut their old geometry out of the merged Buildings_ chunk meshes
            int cutTris = 0, keptTris = 0, clippedTris = 0, protectedTris = 0;
            Directory.CreateDirectory("Assets/Sidney/Town/Generated/Cut");
            var touching = new List<Lot>();
            foreach (var mf in townRoot.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name.StartsWith("Buildings_")))
            {
                var src = mf.sharedMesh; if (!src) continue;
                if (!src.isReadable) { Log.Add("not readable: " + src.name); continue; }
                var verts = src.vertices; var l2w = mf.transform.localToWorldMatrix; var w2l = l2w.inverse;
                var dst = UnityEngine.Object.Instantiate(src); dst.name = src.name + "_cut";
                var clip = new Clipper(src, Protected);
                var subs = new List<List<int>>();
                for (int sm = 0; sm < src.subMeshCount; sm++)
                {
                    var tri = src.GetTriangles(sm); var keep = new List<int>(tri.Length);
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        var a = l2w.MultiplyPoint3x4(verts[tri[t]]); var b = l2w.MultiplyPoint3x4(verts[tri[t + 1]]); var c = l2w.MultiplyPoint3x4(verts[tri[t + 2]]);
                        // an old eave in the air just past a lot whose data says its eaves reach further ("eaveCut")
                        if (lots.Any(l => InEave(l, a) && InEave(l, b) && InEave(l, c)) && !Protected(a) && !Protected(b) && !Protected(c)) { cutTris++; continue; }
                        touching.Clear();
                        foreach (var l in lots) if (Clipper.Touches(l, a, b, c)) touching.Add(l);
                        if (touching.Count == 0) { keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]); keptTris++; continue; }
                        var cen = (a + b + c) / 3f;
                        // wholly inside one lot and clear of anything protected: it goes
                        if (touching.Count == 1 && InLot(touching[0], a) && InLot(touching[0], b) && InLot(touching[0], c)
                            && !Protected(a) && !Protected(b) && !Protected(c) && !Protected(cen)) { cutTris++; continue; }
                        if (touching.Count == 1 && Protected(a) && Protected(b) && Protected(c) && Protected(cen)) { keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]); protectedTris++; continue; }
                        // reaches into a lot (or several): clip, keep what lies outside them and what a protected building owns
                        clip.Keep(tri[t], tri[t + 1], tri[t + 2], touching, l2w, w2l, keep); clippedTris++;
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
                if (lots.Any(l => InLot(l, p, 0.5f)) && !InShop(p)) { UnityEngine.Object.DestroyImmediate(t.gameObject); colRemoved++; }
            }
            // ---- what already stands beside the lots: their neighbours' footprints, the old buildings, the cozy-town houses
            var cozy = new List<Obb>();
            var cozyParent = townRoot.parent ? townRoot.parent.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Cozy buildings") : null;
            if (cozyParent) foreach (Transform b in cozyParent) cozy.Add(Obb.Of(b, LocalExtent(b)));
            bool Occupied(Vector3 p, Lot self)
            {
                foreach (var l in lots) if (l != self && new Box { c = l.c, s = l.s, yaw = l.yaw }.Contains2D(p, 0)) return true;
                foreach (var k in kept) if (k.Contains2D(p, 0)) return true;
                foreach (var o in cozy) if (o.Contains(p)) return true;
                return false;
            }
            // free ground beyond a side of the lot (side -1 left, +1 right, 0 back), up to 1.6 m
            float Gap(Lot l, int side)
            {
                var rot = Quaternion.Euler(0, l.yaw, 0); float gap = 1.6f;
                for (int k = 0; k < 3; k++)
                {
                    float u = (k - 1) * 0.4f;
                    var edge = side == 0 ? new Vector3(u * l.s.x, 0, -l.s.z / 2) : new Vector3(side * l.s.x / 2, 0, u * l.s.z);
                    var outward = side == 0 ? Vector3.back : new Vector3(side, 0, 0);
                    for (float d = 0.1f; d < gap; d += 0.1f)
                        if (Occupied(l.c + rot * (edge + outward * d), l)) { gap = d - 0.1f; break; }
                }
                return Mathf.Max(0, gap);
            }
            // ---- place the new kit: best fit per footprint, never the same design twice in a row
            var recent = new Queue<string>(); int placed = 0, squeezed = 0;
            var rng = new System.Random(717);
            int openLots = 0;
            foreach (var l in lots.Where(l => l.open)) { openLots++; Log.Add("open ground at " + l.c.ToString("F1") + ": the old building is cut out and nothing is built (\"open\" in the layout)"); }
            foreach (var l in lots.Where(l => !l.venue && !l.joined && !l.open).OrderBy(l => Mathf.Round(l.c.z / 30)).ThenBy(l => l.c.x))
            {
                // a named design (House 1) stands only on the lot whose layout entry names it, at its own size
                var named = l.kit != null ? metas.FirstOrDefault(m => m.id == l.kit) : null;
                if (l.kit != null && named == null) Log.Add("REVIEW lot at " + l.c.ToString("F1") + " names kit " + l.kit + ", which has no model or meta: best fit used instead");
                float W = l.s.x, D = l.s.z;
                Meta best = null; float bestSx = 1, bestSz = 1;
                if (named != null)
                {
                    // A design the data names (House 1-3's "kit", a decorative storefront's "shopKit") stands at its own
                    // size and takes no part in the chooser: it draws no random number and never enters `recent`.  So
                    // naming a kit on one lot can never change which kit its neighbours are given — without this, fixing
                    // one lot shifted the random stream and reshuffled designs all along the street.
                    best = named;                                                // never stretched
                    RemapToShared(CozyDir + best.id + ".fbx");
                }
                else
                {
                    var pool = metas.Where(m => !m.named && (l.want == "house" ? m.kind == "house" || m.kind == "cottage" : l.want == "apartment" ? m.kind == "apartment" : m.kind == "shoprow" || m.kind == "shop")).ToList();
                    if (pool.Count == 0) pool = metas.Where(m => !m.named && m.kind != "far").ToList();
                    if (pool.Count == 0) continue;
                    bool tall = l.s.y > 6.5f;
                    float gapL = Gap(l, -1), gapR = Gap(l, 1), gapB = Gap(l, 0);
                    float bestScore = float.MaxValue;
                    foreach (var m in pool)
                    {
                        // the walls fill the lot, but the eaves / balconies may only reach half the free ground beside it
                        float sx = Mathf.Min(Mathf.Clamp(W / m.w, 0.82f, 1.18f), (W / 2 + gapL / 2) / Mathf.Max(0.5f, -m.ext.min.x), (W / 2 + gapR / 2) / Mathf.Max(0.5f, m.ext.max.x));
                        float sz = Mathf.Min(Mathf.Clamp(D / m.d, 0.82f, 1.18f), (D + gapB / 2) / Mathf.Max(0.5f, -m.ext.min.z));
                        float squash = Mathf.Max(0, 0.82f - sx) + Mathf.Max(0, 0.82f - sz);      // does not fit even at the smallest scale
                        sx = Mathf.Max(sx, 0.82f); sz = Mathf.Max(sz, 0.82f);
                        // a design close to the lot's size (little stretching) whose walls still fill it once it is sized to fit
                        float fit = Mathf.Abs(m.w - W) / W + Mathf.Abs(m.w * sx - W) / W * 0.5f + (Mathf.Abs(m.d - D) / D + Mathf.Abs(m.d * sz - D) / D * 0.5f) * 0.7f;
                        float score = fit + squash * 4 + (recent.Contains(m.id) ? 0.6f : 0) + (l.want == "house" && tall != (m.floors >= 2) ? 0.35f : 0) + (float)rng.NextDouble() * 0.15f;
                        if (score < bestScore) { bestScore = score; best = m; bestSx = sx; bestSz = sz; }
                    }
                    if (best == null) continue;
                }
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CozyDir + best.id + ".fbx");
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.transform.SetParent(parent); go.name = best.id;
                if (named == null && bestSx < Mathf.Clamp(W / best.w, 0.82f, 1.18f) - 0.005f) squeezed++;
                var fwd = Fwd(l.yaw); var right = Quaternion.Euler(0, l.yaw, 0) * Vector3.right;
                var front = named != null ? Front(l) : l.c + fwd * (D / 2);
                // on the ground at its corners (lowest, so no corner floats); the old building's base when the ground is not found
                float oldBase = l.c.y - l.s.y / 2; var heights = new List<float>(); var anyGround = new List<float>();
                float hw = best.w * bestSx / 2, dd = best.d * bestSz;
                foreach (var q in new[] { new Vector2(-hw, -0.3f), new Vector2(hw, -0.3f), new Vector2(-hw, -dd + 0.3f), new Vector2(hw, -dd + 0.3f), new Vector2(0, -0.6f) })
                {
                    float g = GroundAt(front + right * q.x + fwd * q.y);
                    if (float.IsNaN(g)) continue;
                    anyGround.Add(g);
                    if (Mathf.Abs(g - oldBase) < 0.6f) heights.Add(g);       // a raised plaza or mound next door is not this lot's ground
                }
                float gy = heights.Count > 0 ? heights.Min() : anyGround.Count > 0 ? anyGround.Min() : oldBase;
                go.transform.position = new Vector3(front.x, gy, front.z);
                go.transform.rotation = Quaternion.Euler(0, l.yaw, 0);
                go.transform.localScale = new Vector3(bestSx, (bestSx + bestSz) / 2, bestSz);
                if (named != null) Log.Add((l.decorative ? "decorative storefront " : "named kit ") + best.id + " on the lot at " + l.c.ToString("F1") + " (front " + front.ToString("F2") + ", yaw " + l.yaw + ")"
                    + (l.decorative ? ", " + best.w.ToString("F1") + " x " + best.d.ToString("F1") + " x " + best.h.ToString("F1") + " m in place of " + W.ToString("F1") + " x " + D.ToString("F1") + " x " + l.s.y.ToString("F1") + " m" : ""));
                var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, best.h / 2, -best.d / 2); col.size = new Vector3(best.w, best.h, best.d);
                if (best.id.StartsWith("cozy_house_", StringComparison.Ordinal) || best.id.StartsWith("cozy_cottage_", StringComparison.Ordinal))
                    SidneyHousing.AlignResidentialBuilding(go.transform);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
                // a decorative storefront is scenery: exterior and collision only.  The marker keeps the passes that turn a kit
                // into a real venue (SidneyPolish.NewShops, SidneyRestaurant) off it, so it never gains a room, a door or a
                // shopping interaction, and it keeps its approved size in Separate.  No Approach: it has no front path.
                if (l.decorative) go.AddComponent<SidDecorativeFacade>();
                else if (named != null) Approach(go.transform, best);
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
                // only a design the chooser picked counts towards "never the same twice in a row"; a kit the data
                // names is fixed, so it must not steer its neighbours' choices either
                if (named == null) { recent.Enqueue(best.id); if (recent.Count > 3) recent.Dequeue(); }
                placed++;
                // the strips of the old footprint the new walls no longer cover must have ground under them
                int bare = 0;
                foreach (var q in new[] { new Vector2(-W / 2 + 0.25f, -D / 2), new Vector2(W / 2 - 0.25f, -D / 2), new Vector2(0, -D + 0.25f), new Vector2(-W / 2 + 0.25f, -D + 0.25f), new Vector2(W / 2 - 0.25f, -D + 0.25f) })
                {
                    var p = front + right * q.x + fwd * q.y;
                    if (Mathf.Abs(q.x) > hw + 0.1f || -q.y > dd + 0.1f) { if (float.IsNaN(GroundAt(p))) bare++; }
                }
                if (bare > 0) Log.Add("REVIEW no ground found beside " + best.id + " at " + front.ToString("F1") + " (" + bare + " of the uncovered lot edge samples)");
            }
            Log.Add("replaced old buildings: " + placed + "/" + lots.Count + " (cut " + cutTris + " tris, clipped " + clippedTris + " at lot edges, kept " + keptTris + ", protected " + protectedTris
                + ", colliders removed " + colRemoved + "); " + squeezed + " sized down so their eaves stay clear of their neighbours"
                + "; " + openLots + " lots left as open ground, " + lots.Count(l => l.decorative && !l.skip) + " decorative storefronts");
            Physics.SyncTransforms();
            Separate(townRoot.parent ? townRoot.parent : townRoot, kept, new HashSet<string>(metas.Where(m => m.named).Select(m => m.id)));
        }

        static float Num(object o) => Convert.ToSingle(o, System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>A layout collider's "joins": [x, z] (the centre of the neighbouring old building's box that a two-lot
        /// design also takes), or null.</summary>
        static Vector2? Joins(Dictionary<string, object> c)
        {
            var j = c.L("joins");
            return j != null && j.Count >= 2 ? new Vector2(Num(j[0]), Num(j[1])) : (Vector2?)null;
        }
        /// <summary>Pair every two-lot lot with the lot its "joins" names (facing the same way, box centre within 5 cm).  The
        /// joined lot is still cut out (its old building and its collision go) but gets no kit of its own.</summary>
        static void ResolveJoins(List<Lot> lots)
        {
            foreach (var l in lots.Where(l => l.joins.HasValue))
            {
                var j = l.joins.Value;
                l.join = lots.FirstOrDefault(o => o != l && !o.venue && Mathf.Abs(Mathf.DeltaAngle(o.yaw, l.yaw)) < 1f && new Vector2(o.c.x - j.x, o.c.z - j.y).magnitude < 0.05f);
                if (l.join == null) { Log.Add("REVIEW lot at " + l.c.ToString("F1") + " joins a lot at " + j.ToString("F2") + " that is not a rebuilt lot facing the same way: built on its own lot"); continue; }
                l.join.joined = true;
                Log.Add("lot at " + l.c.ToString("F1") + " (kit " + l.kit + ") takes the lot at " + l.join.c.ToString("F1") + " as well");
            }
        }
        /// <summary>Where a named kit stands: the centre of its lot's front, or for a two-lot design the middle of both lots
        /// across that front (the front line stays the one of the lot that names it).</summary>
        static Vector3 Front(Lot l)
        {
            var right = Quaternion.Euler(0, l.yaw, 0) * Vector3.right;
            var front = l.c + Fwd(l.yaw) * (l.s.z / 2);
            if (l.join == null) return front;
            float o = Vector3.Dot(l.join.c - l.c, right);
            float u0 = Mathf.Min(-l.s.x / 2, o - l.join.s.x / 2), u1 = Mathf.Max(l.s.x / 2, o + l.join.s.x / 2);
            return front + right * ((u0 + u1) / 2);
        }

        /// <summary>The saved-scene side of "eaveCut" (InEave): on a named house's lot, the old eaves in the air past its cut
        /// area leave the merged Buildings_ meshes (already generated assets: Generated/Cut), and their colliders follow.
        /// Every other old building box near it is protected, as the full build protects the buildings that stay.
        /// Idempotent: a second run finds nothing left to cut.</summary>
        static int CutEaves(Transform town, List<Dictionary<string, object>> colliders)
        {
            var lots = colliders.Where(c => c.Has("kit") && c.Has("eaveCut") && c.F("eaveCut") > 0)
                .Select(c => new Lot { c = c.V3("c"), s = c.V3("s"), yaw = c.F("yaw"), frontPad = 3.4f, eave = c.F("eaveCut") }).ToList();
            if (lots.Count == 0) return 0;
            var stays = colliders.Where(c => c.S("kind", "solid") == "solid" && c.Has("c") && c.V3("s").y >= 2.5f && !lots.Any(l => (l.c - c.V3("c")).sqrMagnitude < 0.01f))
                .Select(c => new Box { c = c.V3("c"), s = c.V3("s"), yaw = c.F("yaw") }).Where(b => lots.Any(l => (b.c - l.c).sqrMagnitude < 60 * 60)).ToList();
            bool Protected(Vector3 p) => stays.Any(k => p.y < k.Top + 0.3f && k.Contains2D(p, 0.3f));
            int total = 0;
            foreach (var mf in town.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name.StartsWith("Buildings_", StringComparison.Ordinal)))
            {
                var mesh = mf.sharedMesh; if (!mesh || !mesh.isReadable) continue;
                var verts = mesh.vertices; var l2w = mf.transform.localToWorldMatrix;
                var subs = new List<int[]>(); int removed = 0;
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                {
                    var tri = mesh.GetTriangles(sm); var keep = new List<int>(tri.Length);
                    for (int t = 0; t + 2 < tri.Length; t += 3)
                    {
                        var a = l2w.MultiplyPoint3x4(verts[tri[t]]); var b = l2w.MultiplyPoint3x4(verts[tri[t + 1]]); var c = l2w.MultiplyPoint3x4(verts[tri[t + 2]]);
                        if (lots.Any(l => InEave(l, a) && InEave(l, b) && InEave(l, c)) && !Protected(a) && !Protected(b) && !Protected(c)) { removed++; continue; }
                        keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]);
                    }
                    subs.Add(keep.ToArray());
                }
                if (removed == 0) continue;
                string path = AssetDatabase.GetAssetPath(mesh);
                if (!path.StartsWith("Assets/Sidney/Town/Generated/", StringComparison.Ordinal)) { Log.Add("REVIEW " + mf.name + ": its mesh is not a generated asset (" + path + "); old eaves not cut"); continue; }
                for (int sm = 0; sm < subs.Count; sm++) mesh.SetTriangles(subs[sm], sm);
                mesh.RecalculateBounds(); EditorUtility.SetDirty(mesh);
                foreach (var mc in mf.GetComponents<MeshCollider>()) if (mc.sharedMesh == mesh) { mc.sharedMesh = null; mc.sharedMesh = mesh; }
                Log.Add("old eaves: " + removed + " triangles in the air past a named house's lot cut from " + mf.name + " (" + path + ")");
                total += removed;
            }
            return total;
        }

        /// <summary>A named design whose frontage was planned again: a two-lot design ("joins", House 2) or one with its own
        /// driveway (meta "drive", House 3 on its own lot).  The props the layout no longer lists where it, its front path or
        /// its driveway stand leave the saved scene with it (InstallNamedKits).</summary>
        static bool Replanned(Lot lot, Meta meta) => lot.join != null || meta.drive != null && meta.drive.Length >= 3;

        const string ApproachDir = "Assets/Sidney/Town/Generated/Approach";
        /// <summary>A named house's own way to the street (House 2): stepping stones from its porch steps and, when it has a
        /// garage (meta "drive"), a paved driveway from the garage door, each running forward to the pavement (SidneySurface),
        /// as SidHousing.Path lays them for a house built in the game.  A mesh asset under the house
        /// (SidHouseGrounding.ApproachName, left out of the house's extent), replaced on every run.</summary>
        static void Approach(Transform house, Meta meta)
        {
            foreach (var old in house.Cast<Transform>().Where(t => t.name == SidHouseGrounding.ApproachName).ToList()) UnityEngine.Object.DestroyImmediate(old.gameObject);
            if (meta.drive == null || meta.drive.Length < 3) return;
            // model-space z just short of the pavement (or the road), straight out from x
            float Edge(float x, float from)
            {
                for (float z = from; z < from + 12f; z += 0.1f)
                {
                    var w = house.position + house.rotation * new Vector3(x, 0, z);
                    if (SidneySurface.ClassAt(w) == SidneySurface.Pave || SidneySurface.IsRoad(w)) return z - 0.05f;
                }
                return from + 4f;
            }
            var kit = new SidHousingMesh(); int seed = 17; foreach (var ch in house.name) seed = seed * 31 + ch;
            float walkFrom = meta.porch + 0.15f, walkTo = Edge(meta.door.x, walkFrom);
            SidHousing.Stones(kit, house, meta.door.x, walkFrom, walkTo, house.position.y, seed);
            float x0 = meta.drive[0], x1 = meta.drive[1], dz = meta.drive[2];
            float driveTo = Mathf.Min(Edge(x0 + 0.2f, dz), Edge(x1 - 0.2f, dz));
            SidHousing.Pavers(kit, house, x0 - 0.15f, x1 + 0.15f, dz, driveTo, house.position.y, seed);
            Directory.CreateDirectory(ApproachDir);
            string path = ApproachDir + "/" + house.name + "_" + Mathf.RoundToInt(house.position.x * 100) + "_" + Mathf.RoundToInt(house.position.z * 100) + ".asset";
            var mesh = kit.Build(SidHouseGrounding.ApproachName + " " + house.name);
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path)) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject(SidHouseGrounding.ApproachName); go.transform.SetParent(house, false);
            var ls = house.lossyScale; go.transform.localScale = new Vector3(1 / Mathf.Max(1e-4f, ls.x), 1 / Mathf.Max(1e-4f, ls.y), 1 / Mathf.Max(1e-4f, ls.z));
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = SidneyCozyTown.ToyMat("M_HouseTrim", Color.white);
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            Log.Add(house.name + ": front path to " + walkTo.ToString("F2") + " m and driveway to " + driveTo.ToString("F2") + " m in front of its wall");
        }

        /// <summary>The saved scene: lay every named house's front path and driveway again (Approach), e.g. after the street
        /// surface in front of it changed (SidneyStreetWidth.Install: the pavement moved in and a verge lies between).
        /// Returns the houses refreshed.</summary>
        internal static int RefreshApproaches(Transform town)
        {
            var story = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Storybook buildings");
            if (!story) { Log.Add("REVIEW no 'Storybook buildings': no approaches refreshed"); return 0; }
            var metas = LoadMeta(); int n = 0;
            foreach (Transform house in story)
            {
                var meta = metas.FirstOrDefault(m => m.id == house.name);
                if (meta == null || !meta.named || meta.drive == null || meta.drive.Length < 3) continue;
                Approach(house, meta); n++;
            }
            return n;
        }

        /// <summary>Point a kit model's embedded materials at the shared Sidney materials of the same name (vertex-coloured
        /// toy look), as the venue producers do for their kits; a model fresh from make_buildings.py has none yet.
        /// True when something changed.</summary>
        internal static bool RemapToShared(string path)
        {
            var imp = AssetImporter.GetAtPath(path) as ModelImporter; if (!imp) return false;
            var mapped = imp.GetExternalObjectMap();
            bool changed = false;
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>())
            {
                var shared = AssetDatabase.LoadAssetAtPath<Material>("Assets/Sidney/Materials/" + m.name + ".mat");
                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name);
                if (shared && (!mapped.TryGetValue(id, out var cur) || cur != shared)) { imp.AddRemap(id, shared); changed = true; }
            }
            if (changed) imp.SaveAndReimport();
            return changed;
        }

        // ------------------------------------------------------------ named kits on the saved scene
        const string ScenePath = "Assets/Sidney/Scenes/Sidney.unity";

        /// <summary>The saved-scene side of a layout collider's "kit" (House 1 on Bevan Avenue 270): the storybook building
        /// standing on that lot (its pivot is the lot's front centre) is swapped for the named kit at the same pivot and yaw,
        /// at its own size, with the kit buildings' collision (as SidneyPolish.Collision gives them) and repairs
        /// (SidneyScenePolish.RepairKit).  A housing plot built on the old house keeps its id (it is derived from that
        /// pivot) and now holds the new one.  The lot's yard pieces and its mailbox that the layout no longer lists (the
        /// Town Planner's removals, deleted from sidney_layout.json) leave the scene as well.  A full build does the
        /// same through Buildings and the props pass.  Then PlayerOnly.  Idempotent.</summary>
        [MenuItem("Sidney Harbor/Install named kits on their lots (saved scene)")]
        public static void InstallNamedKits()
        {
            Log.Clear();
            Log.Add("SidneyRebuild.InstallNamedKits " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var town = GameObject.Find("Sidney (town)");
            if (!town) throw new Exception("SidneyRebuild: 'Sidney (town)' not found in " + ScenePath);
            SidneyTownBuilder.Root = town.transform;
            var layout = SidneyTownBuilder.LoadLayout();
            var story = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Storybook buildings");
            if (!story) throw new Exception("SidneyRebuild: no 'Storybook buildings' in the saved scene");
            var metas = LoadMeta();
            var housing = UnityEngine.Object.FindAnyObjectByType<SidHousing>();
            var swappedHouses = new List<GameObject>();
            var touchedPlots = new List<SidHousePlot>();          // plots on the rebuilt lots (a joined lot's too)
            var areas = new List<(Transform house, Meta meta)>();  // the named houses, for the props the layout no longer lists
            int swapped = 0, already = 0, joinedGone = 0;
            var colliders = layout.L("colliders").OfType<Dictionary<string, object>>().ToList();
            List<Transform> StandingAt(Vector3 p) => story.Cast<Transform>().Where(t => new Vector2(t.position.x - p.x, t.position.z - p.z).magnitude < 0.05f).ToList();
            foreach (var c in colliders)
            {
                if (!c.Has("kit")) continue;
                string kit = c.S("kit"); var meta = metas.FirstOrDefault(m => m.id == kit);
                if (meta == null) throw new Exception("SidneyRebuild: the layout names kit " + kit + ", which has no model in " + CozyDir + " or no meta");
                var ctr = c.V3("c"); var size = c.V3("s"); float yaw = c.F("yaw");
                var lot = new Lot { c = ctr, s = size, yaw = yaw, kit = kit, joins = Joins(c) };
                // a two-lot design (House 2): the neighbouring lot's old building box it joins, and the house standing on it
                if (lot.joins.HasValue)
                {
                    var j = lot.joins.Value;
                    var jc = colliders.FirstOrDefault(o => o != c && o.S("kind", "solid") == "solid" && o.Has("c") && new Vector2(o.V3("c").x - j.x, o.V3("c").z - j.y).magnitude < 0.05f && Mathf.Abs(Mathf.DeltaAngle(o.F("yaw"), yaw)) < 1f);
                    if (jc == null) { Log.Add("REVIEW lot at " + ctr.ToString("F2") + " (kit " + kit + ") joins a lot at " + j.ToString("F2") + " that has no old building box facing the same way; nothing changed"); continue; }
                    lot.join = new Lot { c = jc.V3("c"), s = jc.V3("s"), yaw = jc.F("yaw") };
                }
                var front = Front(lot);
                if (RemapToShared(CozyDir + kit + ".fbx")) Log.Add(kit + ": its materials now point at the shared Sidney materials");
                if (lot.join != null)
                {
                    // the joined lot's own house goes (its plot with it: SidneyHousing.InstallHouseTypes re-plots the lots)
                    var jfront = lot.join.c + Fwd(lot.join.yaw) * (lot.join.s.z / 2);
                    foreach (var gone in StandingAt(jfront).Where(t => t.name != kit))
                    {
                        if (housing) foreach (var p in housing.plots.Where(p => p.existingHouse == gone.gameObject)) { touchedPlots.Add(p); p.existingHouse = null; Log.Add("plot " + p.id + " (" + p.label + ") lost its house: its lot is taken by " + kit); }
                        if (housing) housing.neighborhoodBackdropHomes.Remove(gone.gameObject);
                        Log.Add("removed " + gone.name + " at " + gone.position.ToString("F2") + ": its lot is part of " + kit + "'s two lots");
                        UnityEngine.Object.DestroyImmediate(gone.gameObject); joinedGone++;
                    }
                }
                var onLot = StandingAt(front).Where(t => t.name == kit).ToList();
                if (onLot.Count == 0) onLot = StandingAt(ctr + Fwd(yaw) * (size.z / 2));
                if (onLot.Count != 1) { Log.Add("REVIEW lot at " + ctr.ToString("F2") + " (kit " + kit + "): " + onLot.Count + " storybook buildings stand on its front centre " + front.ToString("F2") + "; nothing changed"); continue; }
                var was = onLot[0];
                if (housing) touchedPlots.AddRange(housing.plots.Where(p => p.existingHouse == was.gameObject));
                if (was.name == kit && (was.localScale - Vector3.one).sqrMagnitude < 1e-6f && new Vector2(was.position.x - front.x, was.position.z - front.z).magnitude < 0.05f)
                {
                    // the model may have been regenerated since: its collision mesh and navmesh footprint follow it
                    foreach (var mc in was.GetComponentsInChildren<MeshCollider>(true))
                    {
                        var mf = mc.GetComponent<MeshFilter>();
                        if (mf && mf.sharedMesh) mc.sharedMesh = SidneyMeshRepair.CollisionMesh(mf);
                    }
                    // a part the model gained since (House 2's garage door) gets its collision too
                    bool Support(Transform t) { for (; t && t != was; t = t.parent) if (t.name.StartsWith(SidHouseGrounding.SupportName, StringComparison.Ordinal)) return true; return false; }
                    foreach (var mf in was.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh && !m.GetComponent<Collider>() && m.name != SidHouseGrounding.ApproachName && !Support(m.transform)).ToList())
                        mf.gameObject.AddComponent<MeshCollider>().sharedMesh = SidneyMeshRepair.CollisionMesh(mf);
                    var obstacle = was.GetComponent<UnityEngine.AI.NavMeshObstacle>();
                    if (obstacle) { var e = LocalExtent(was); obstacle.center = new Vector3(e.center.x, 1, e.center.z); obstacle.size = new Vector3(e.size.x, 2, e.size.z); }
                    Approach(was, meta); if (Replanned(lot, meta)) areas.Add((was, meta));
                    already++; swappedHouses.Add(was.gameObject); Log.Add(kit + " already stands on the lot at " + front.ToString("F2") + " (collision and navmesh footprint refreshed from the model)"); continue;
                }
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CozyDir + kit + ".fbx");
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.name = kit;
                go.transform.SetParent(story, false); go.transform.SetSiblingIndex(was.GetSiblingIndex());
                go.transform.SetPositionAndRotation(new Vector3(front.x, was.position.y, front.z), Quaternion.Euler(0, yaw, 0));
                go.transform.localScale = Vector3.one;
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
                SidneyScenePolish.RepairKit(go.transform);
                // a house moved off its old pivot (a two-lot design) settles on the ground there, as the full build does
                if (lot.join != null) { Physics.SyncTransforms(); SidneyHousing.AlignResidentialBuilding(go.transform); }
                // collision as the build gives every kit building: the exact mesh (without flower boxes and lantern glass) and a
                // slim box inside the walls, low enough to stay under any roof
                var box = go.AddComponent<BoxCollider>();
                box.size = new Vector3(Mathf.Max(1, meta.w - 1.2f), meta.h * 0.6f, Mathf.Max(1, meta.d - 1.2f)); box.center = new Vector3(0, box.size.y / 2, -meta.d / 2);
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh)) mf.gameObject.AddComponent<MeshCollider>().sharedMesh = SidneyMeshRepair.CollisionMesh(mf);
                // the plot's house carves its footprint out of the navmesh while it stands (as SidneyHousing.Install sets it up)
                var ext = LocalExtent(go.transform);
                var ob = go.AddComponent<UnityEngine.AI.NavMeshObstacle>();
                ob.shape = UnityEngine.AI.NavMeshObstacleShape.Box; ob.center = new Vector3(ext.center.x, 1, ext.center.z); ob.size = new Vector3(ext.size.x, 2, ext.size.z);
                ob.carving = true; ob.carveOnlyStationary = true;
                Approach(go.transform, meta); if (Replanned(lot, meta)) areas.Add((go.transform, meta));
                if (housing)
                {
                    foreach (var p in housing.plots) if (p.existingHouse == was.gameObject) { p.existingHouse = go; Log.Add("plot " + p.id + " (" + p.label + ") now holds " + kit); }
                    for (int i = 0; i < housing.neighborhoodBackdropHomes.Count; i++) if (housing.neighborhoodBackdropHomes[i] == was.gameObject) housing.neighborhoodBackdropHomes[i] = go;
                    EditorUtility.SetDirty(housing);
                }
                Log.Add("swapped " + was.name + " (scale " + was.localScale.ToString("F3") + ") for " + kit + " at " + go.transform.position.ToString("F3") + " yaw " + yaw);
                UnityEngine.Object.DestroyImmediate(was.gameObject);
                swappedHouses.Add(go); swapped++;
            }
            // old eaves in the air just past a named house's lot whose data says they reach further ("eaveCut"; the full build cuts
            // them with the lot): they come out of the chunk meshes as they are now
            CutEaves(town.transform, colliders);
            // the yard pieces and mailbox of those lots that the layout data no longer lists
            int removed = 0;
            var props = layout.L("props").Cast<Dictionary<string, object>>().Select(p => (id: p.S("id"), pos: p.V3("pos"))).ToList();
            bool Listed(GameObject g) => props.Any(p => p.id == g.name && new Vector2(p.pos.x - g.transform.position.x, p.pos.z - g.transform.position.z).magnitude < 2.5f);
            if (housing)
            {
                foreach (var plot in housing.plots.Where(p => p.existingHouse && swappedHouses.Contains(p.existingHouse) || touchedPlots.Contains(p)).Distinct().ToList())
                {
                    var gone = plot.existingYard.Where(g => g && !Listed(g)).ToList();
                    var post = housing.AuthoredMailbox(plot);
                    if (post && !Listed(post.gameObject)) gone.Add(post.gameObject);
                    foreach (var g in gone)
                    {
                        Log.Add("plot " + plot.id + ": removed " + g.name + " at " + g.transform.position.ToString("F2") + " (no longer in sidney_layout.json)");
                        plot.existingYard.Remove(g); plot.buildOnlyYard.Remove(g);
                        UnityEngine.Object.DestroyImmediate(g); removed++;
                    }
                    plot.existingYard.RemoveAll(g => !g);
                }
                EditorUtility.SetDirty(housing);
            }
            // the town props the layout no longer lists where a named house now stands, on its front path or driveway, or in its
            // front garden (the Town Planner's hedge and street tree on the frontage, which belong to no plot); anything on the
            // pavement or the road (lamps, parked cars) is left alone
            var kinds = new HashSet<string>(props.Select(p => p.id).Concat(new[] { "hedge", "street_tree", "garden_tree", "shrub", "flowerbed_long", "mailbox_post" }));
            var propRoot = town.transform.Find("Props");
            bool OnLots(Vector3 p) => areas.Any(a =>
            {
                if (!a.house) return false;
                var l = Quaternion.Inverse(a.house.rotation) * (p - a.house.position);
                bool walls = Mathf.Abs(l.x) < a.meta.w / 2 + 0.3f && l.z > -a.meta.d - 0.3f && l.z < a.meta.porch;
                bool path = Mathf.Abs(l.x - a.meta.door.x) < 0.9f && l.z > 0 && l.z < 10f;
                bool drive = a.meta.drive != null && l.x > a.meta.drive[0] - 0.4f && l.x < a.meta.drive[1] + 0.4f && l.z > a.meta.drive[2] && l.z < 10f;
                // the front garden across the house's width up to the pavement (the Town Planner's street tree on
                // Bevan Avenue 288's frontage); the pavement itself is left alone below
                bool frontage = Mathf.Abs(l.x) < a.meta.w / 2 + 0.3f && l.z > 0 && l.z < 10f;
                return walls || path || drive || frontage;
            });
            if (propRoot)
                foreach (var t in propRoot.Cast<Transform>().ToList())
                {
                    if (!kinds.Contains(t.name) || !OnLots(t.position) || Listed(t.gameObject)) continue;
                    if (SidneySurface.ClassAt(t.position) == SidneySurface.Pave || SidneySurface.IsRoad(t.position)) continue;
                    Log.Add("removed " + t.name + " at " + t.position.ToString("F2") + " (no longer in sidney_layout.json)");
                    if (housing) foreach (var p in housing.plots) { p.existingYard.Remove(t.gameObject); p.buildOnlyYard.Remove(t.gameObject); }
                    UnityEngine.Object.DestroyImmediate(t.gameObject); removed++;
                }
            // and no garden dressing (a tree, a shrub, a planter) is left standing inside such a house's walls or porch
            var plants = new[] { "tree", "shrub", "bush", "flower", "hedge", "planter", "fern", "tuft", "grass", "clump", "rock", "boulder", "bench", "pot" };
            bool InWalls(Vector3 p) => areas.Any(a =>
            {
                if (!a.house) return false;
                var l = Quaternion.Inverse(a.house.rotation) * (p - a.house.position);
                return Mathf.Abs(l.x) < a.meta.w / 2 && l.z > -a.meta.d && l.z < a.meta.porch && Mathf.Abs(l.y) < 3f;
            });
            var seen = new HashSet<GameObject>();
            // (the garden dressing is a root of its own, not under the town)
            foreach (var t in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Transform>(true)).ToList())
            {
                if (!t || t == town.transform || InKit(t) || !plants.Any(t.name.ToLowerInvariant().Contains) || !t.GetComponentInChildren<Renderer>(true)) continue;
                var g = PrefabUtility.GetOutermostPrefabInstanceRoot(t.gameObject) ?? t.gameObject;
                if (!seen.Add(g) || g == town || !g.transform.parent || areas.Any(a => a.house && g.transform.IsChildOf(a.house)) || g.GetComponentsInChildren<Renderer>(true).Length > 12 || !InWalls(g.transform.position)) continue;
                // a layout prop is data: it is reported, not removed (sidney_layout.json decides)
                if (propRoot && g.transform.parent == propRoot) { Log.Add("REVIEW " + g.name + " at " + g.transform.position.ToString("F2") + " (sidney_layout.json) stands under a named house's porch roof"); continue; }
                Log.Add("removed " + g.name + " at " + g.transform.position.ToString("F2") + " (" + (g.transform.parent ? g.transform.parent.name : "") + "): it stood inside a named house");
                if (housing) foreach (var p in housing.plots) { p.existingYard.Remove(g); p.buildOnlyYard.Remove(g); p.pairYard.Remove(g); }
                UnityEngine.Object.DestroyImmediate(g); removed++;
            }
            Physics.SyncTransforms();
            Log.Add("named kits: " + swapped + " swapped, " + already + " already in place, " + joinedGone + " joined lots' houses removed; " + removed + " yard pieces, props and mailboxes removed");
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Reports/Sidney/House1");
            File.WriteAllLines("Reports/Sidney/House1/named-kits.txt", Log);
            foreach (var l in Log) Debug.Log("SIDNEY_NAMED_KITS " + l);
        }

        /// <summary>Buildings Update 1.0 on the saved scene, without a rebuild: the layout colliders' "open" and "shopKit"
        /// directives, done the way Buildings does them on a full build (the same lot plan, PlanLots).  It is for a scene that
        /// was not built from that data, such as one taken from another branch, where a rebuild would also strip every pass that
        /// came after the build (housing, landscaping, the venues).  On each such lot: the old building's triangles that lie
        /// wholly in it come out of the merged chunk meshes and their collision, and one that only reaches into the lot is
        /// clipped at its edge with the same Clipper Buildings uses (CutUpdateLots); its layout collision boxes go; the kit building standing on it
        /// goes; and a "shopKit" lot gets that storefront at its own size, as scenery only (SidDecorativeFacade: no room, no
        /// door, no shop) with the collision SidneyPolish.Collision gives a kit building.  The apartment block SidneyPolish.Apartments
        /// made of the apartment kit on the lot (its street door, lobby, roof edge, lift, bench and residents, all under its own
        /// root) goes with the building, as on a full build, where Apartments finds no apartment kit there.  A lot with any other
        /// venue on it (a store's door, a shop, venue, door or home point at street level, a venue's own building, a housing
        /// plot) is never changed: it is reported for review.  The preview writes the same report and changes and saves nothing.  Idempotent: a lot
        /// that is done is left as it is.  Then SidneyTownOverhaul.Navigation (the old footprints become walkable) and
        /// PlayerOnly.</summary>
        [MenuItem("Sidney Harbor/Buildings Update 1.0/Preview on the saved scene")]
        public static void PreviewBuildingsUpdate() => BuildingsUpdate(false);
        [MenuItem("Sidney Harbor/Buildings Update 1.0/Install on the saved scene")]
        public static void InstallBuildingsUpdate() => BuildingsUpdate(true);

        static void BuildingsUpdate(bool apply)
        {
            bool ok = RunBuildingsUpdate(apply);
            if (Application.isBatchMode) EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>The same, for another installer to run first (SidneyNeighbourHomes.Install): saves, never exits.</summary>
        internal static bool RunBuildingsUpdate(bool apply)
        {
            Log.Clear();
            Log.Add("SidneyRebuild." + (apply ? "InstallBuildingsUpdate " : "PreviewBuildingsUpdate ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + (apply ? "" : " - preview: nothing is changed or saved"));
            bool failed = false;
            try
            {
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                var town = GameObject.Find("Sidney (town)");
                if (!town) throw new Exception("'Sidney (town)' not found in " + ScenePath);
                SidneyTownBuilder.Root = town.transform;
                var layout = SidneyTownBuilder.LoadLayout();
                var metas = LoadMeta();
                var parents = new[] { "Storybook buildings", "Cozy buildings" }
                    .Select(n => town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n)).Where(t => t).ToList();
                var story = parents.FirstOrDefault(t => t.name == "Storybook buildings");
                if (!story) throw new Exception("no 'Storybook buildings' in the saved scene");
                var colliderRoot = town.transform.Find("Colliders");
                var housing = UnityEngine.Object.FindAnyObjectByType<SidHousing>();
                Physics.SyncTransforms();

                var plan = PlanLots(layout);
                var update = plan.lots.Where(l => l.open || l.decorative).OrderBy(l => l.c.x).ToList();
                Log.Add("the data: " + update.Count(l => l.decorative) + " \"shopKit\" lots, " + update.Count(l => l.open) + " \"open\" lots (" + plan.lots.Count + " lots in the whole plan)");

                // what may stand on a lot and must never be touched: a venue (its store's door, its building, a shop, venue, door or
                // home point at street level - the rooms behind the doors lie far below the town) or a home
                var venueKinds = new HashSet<SidKind> { SidKind.Shop, SidKind.Restaurant, SidKind.Arcade, SidKind.CoffeeShop, SidKind.Cafe, SidKind.Library,
                    SidKind.Bank, SidKind.Stitchery, SidKind.DepartmentStore, SidKind.Theater, SidKind.Market, SidKind.Florist, SidKind.Thimble, SidKind.Door,
                    SidKind.Plot, SidKind.Garage, SidKind.HomeGarden };
                var venueKits = VenueKitIds();
                var stores = UnityEngine.Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                var points = UnityEngine.Object.FindObjectsByType<SidInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(i => venueKinds.Contains(i.kind) && i.transform.position.y > -5f).ToList();
                var folk = UnityEngine.Object.FindObjectsByType<SidNPC>(FindObjectsInactive.Include, FindObjectsSortMode.None).Where(n => n.homeDoor != Vector3.zero).ToList();
                var done = new List<Lot>();
                int removedBuildings = 0, removedBoxes = 0, removedFlats = 0, placed = 0, already = 0, held = 0;
                foreach (var l in update)
                {
                    string what = (l.decorative ? "storefront " + l.kit : "open ground") + " on the lot at " + l.c.ToString("F1");
                    var front = Front(l); var rot = Quaternion.Euler(0, l.yaw, 0);
                    // (a neighbour home on an open lot is the lot's new use, sidney_cozy.json "homes": SidneyNeighbourHomes owns it)
                    var standing = parents.SelectMany(p => p.Cast<Transform>()).Where(t => t.name.StartsWith("cozy_", StringComparison.Ordinal) && LotPlan.InLot(l, t.position, 0.5f)
                        && !t.GetComponent<SidNeighbourHome>()).ToList();
                    // the apartment block SidneyPolish.Apartments made of the apartment kit standing here: its street door is on the lot
                    // and its roof spot is on that kit's roof.  It goes with the building, as on a full build
                    var flats = stores.Where(s => s && s.kind == SidStore.Kind.Apartment && LotPlan.InLot(l, s.DoorPosition, 0.5f)
                        && standing.Any(k => k.name.StartsWith("cozy_apartment", StringComparison.Ordinal))
                        && s.GetComponentsInChildren<Transform>(true).Any(k => k.name == "Roof arrive" && LotPlan.InLot(l, k.position, 0.5f))).ToList();
                    bool OfFlats(Transform k) => flats.Any(s => k.IsChildOf(s.transform));
                    var why = new List<string>();
                    foreach (var st in stores) if (st && !flats.Contains(st) && LotPlan.InLot(l, st.DoorPosition, 0.5f)) why.Add("the store " + st.label + " (" + st.id + ") has its door at " + st.DoorPosition.ToString("F1"));
                    foreach (var it in points) if (it && !OfFlats(it.transform) && LotPlan.InLot(l, it.transform.position, 0.5f)) why.Add("a " + it.kind + " point (" + it.name + ") at " + it.transform.position.ToString("F1"));
                    foreach (var t in standing) if (venueKits.Contains(t.name)) why.Add("the venue building " + t.name + " stands on it");
                    if (housing)
                        foreach (var p in housing.plots.Where(p => p != null && (standing.Any(t => p.existingHouse == t.gameObject) || p.Contains(l.c) || p.Contains(front))))
                            why.Add("housing plot " + p.id + " (" + p.label + ")");
                    if (why.Count > 0) { Log.Add("REVIEW " + what + ": NOT changed - " + string.Join("; ", why.Distinct())); held++; continue; }

                    bool isDone = l.decorative && standing.Count == 1 && standing[0].name == l.kit && standing[0].GetComponent<SidDecorativeFacade>()
                        && new Vector2(standing[0].position.x - front.x, standing[0].position.z - front.z).magnitude < 0.05f;
                    var goes = isDone ? new List<Transform>() : standing;
                    var boxes = colliderRoot ? colliderRoot.Cast<Transform>().Where(t => (t.name.StartsWith("Collider solid", StringComparison.Ordinal) || t.name.StartsWith("Collider step", StringComparison.Ordinal))
                        && LotPlan.InLot(l, t.position, 0.5f) && !plan.InShop(t.position)).ToList() : new List<Transform>();
                    // the ground the old building stood on: the storefront's corners stand on it, an open lot becomes it
                    int samples = 0, bare = 0;
                    for (float u = -0.4f; u <= 0.41f; u += 0.2f) for (float v = -0.4f; v <= 0.41f; v += 0.2f) { samples++; if (float.IsNaN(GroundAt(l.c + rot * new Vector3(u * l.s.x, 0, v * l.s.z)))) bare++; }
                    Log.Add(what + ": " + (isDone ? "the storefront already stands at " + front.ToString("F2") : goes.Count + " kit building(s) on it") + ", " + boxes.Count + " layout collision box(es); ground under the old footprint "
                        + (samples - bare) + "/" + samples + (bare > 0 ? "  REVIEW " + bare + " samples found no ground" : ""));
                    foreach (var t in goes) Log.Add("  " + (apply ? "removed " : "would remove ") + t.name + " (" + t.parent.name + ", scale " + t.localScale.ToString("F3") + ") at " + t.position.ToString("F2"));
                    foreach (var t in boxes) Log.Add("  " + (apply ? "removed " : "would remove ") + t.name + " at " + t.position.ToString("F1"));
                    foreach (var s in flats) Log.Add("  " + (apply ? "removed " : "would remove ") + "the apartment block " + s.label + " (" + s.id + "): street door, lobby, roof garden and lift, "
                        + s.GetComponentsInChildren<SidWalker>(true).Length + " residents");
                    foreach (var n in folk) if (n && LotPlan.InLot(l, n.homeDoor, 0.5f)) Log.Add("  NOTE the home door of " + n.name + " (" + n.homeDoor.ToString("F1") + ") is on this lot: they keep walking to it");
                    done.Add(l);
                    if (!apply) continue;

                    var oldParent = goes.Count > 0 ? goes[0].parent : null; int sibling = goes.Count > 0 ? goes[0].GetSiblingIndex() : -1;
                    float wasY = goes.Count > 0 ? goes[0].position.y : float.NaN;
                    foreach (var t in goes) UnityEngine.Object.DestroyImmediate(t.gameObject);
                    foreach (var t in boxes) UnityEngine.Object.DestroyImmediate(t.gameObject);
                    foreach (var s in flats) UnityEngine.Object.DestroyImmediate(s.gameObject);
                    removedBuildings += goes.Count; removedBoxes += boxes.Count; removedFlats += flats.Count;
                    if (!l.decorative) continue;
                    if (isDone) { already++; continue; }
                    var meta = metas.FirstOrDefault(m => m.id == l.kit);
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CozyDir + l.kit + ".fbx");
                    if (meta == null || !prefab) throw new Exception("the layout names storefront " + l.kit + ", which has no model in " + CozyDir + " or no meta");
                    RemapToShared(CozyDir + l.kit + ".fbx");
                    Physics.SyncTransforms();
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab); go.name = l.kit;
                    go.transform.SetParent(story, false); if (oldParent == story && sibling >= 0) go.transform.SetSiblingIndex(sibling);
                    // on the ground at its corners (lowest, so no corner floats), as Buildings stands it
                    var fwd = Fwd(l.yaw); var right = rot * Vector3.right;
                    float oldBase = l.c.y - l.s.y / 2; var heights = new List<float>(); var anyGround = new List<float>();
                    float hw = meta.w / 2, dd = meta.d;
                    foreach (var q in new[] { new Vector2(-hw, -0.3f), new Vector2(hw, -0.3f), new Vector2(-hw, -dd + 0.3f), new Vector2(hw, -dd + 0.3f), new Vector2(0, -0.6f) })
                    {
                        float g = GroundAt(front + right * q.x + fwd * q.y);
                        if (float.IsNaN(g)) continue;
                        anyGround.Add(g);
                        if (Mathf.Abs(g - oldBase) < 0.6f) heights.Add(g);
                    }
                    float gy = heights.Count > 0 ? heights.Min() : anyGround.Count > 0 ? anyGround.Min() : !float.IsNaN(wasY) ? wasY : oldBase;
                    go.transform.SetPositionAndRotation(new Vector3(front.x, gy, front.z), Quaternion.Euler(0, l.yaw, 0));
                    go.transform.localScale = Vector3.one;
                    foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
                    foreach (var t in go.GetComponentsInChildren<Transform>(true))
                        GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
                    SidneyScenePolish.RepairKit(go.transform);
                    // collision as a full build ends with it: Buildings' box, slimmed by SidneyPolish.Collision, and the exact mesh
                    var box = go.AddComponent<BoxCollider>();
                    box.size = new Vector3(Mathf.Max(1, meta.w - 1.2f), meta.h * 0.6f, Mathf.Max(1, meta.d - 1.2f)); box.center = new Vector3(0, box.size.y / 2, -meta.d / 2);
                    foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true).Where(m => m.sharedMesh && m.name != SidHouseGrounding.ApproachName
                        && Enumerable.Range(0, m.sharedMesh.subMeshCount).Any(i => m.sharedMesh.GetIndexCount(i) >= 3)))
                        mf.gameObject.AddComponent<MeshCollider>().sharedMesh = SidneyMeshRepair.CollisionMesh(mf);
                    go.AddComponent<SidDecorativeFacade>();
                    placed++;
                    Log.Add("  decorative storefront " + l.kit + " at " + go.transform.position.ToString("F2") + " yaw " + l.yaw + ", " + meta.w.ToString("F1") + " x " + meta.d.ToString("F1") + " x " + meta.h.ToString("F1")
                        + " m in place of " + l.s.x.ToString("F1") + " x " + l.s.z.ToString("F1") + " x " + l.s.y.ToString("F1") + " m");
                }
                int cut = CutUpdateLots(town.transform, done, plan, apply);
                Physics.SyncTransforms();
                int facades = UnityEngine.Object.FindObjectsByType<SidDecorativeFacade>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
                Log.Add("summary: " + done.Count + " lots " + (apply ? "done" : "to do") + ", " + held + " held for review; " + (apply ? "cut " : "would cut ") + cut + " triangles"
                    + (apply ? "; " + removedBuildings + " kit buildings, " + removedFlats + " apartment blocks and " + removedBoxes + " collision boxes removed, " + placed + " storefronts placed, " + already + " already in place" : ""));
                int blocks = UnityEngine.Object.FindObjectsByType<SidStore>(FindObjectsInactive.Include, FindObjectsSortMode.None).Count(s => s.kind == SidStore.Kind.Apartment);
                Log.Add("scene: " + facades + " decorative storefronts; " + blocks + " apartment blocks; " + (housing ? housing.plots.Count + " housing plots" : "no housing") + "; white residential boundaries "
                    + (town.transform.Find("White residential boundaries") ? "present" : "ABSENT"));
                if (apply) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets(); }
            }
            catch (Exception e) { failed = true; Log.Add("EXCEPTION " + e); Debug.LogException(e); }
            Directory.CreateDirectory("Reports/Sidney/BuildingsUpdate");
            File.WriteAllLines("Reports/Sidney/BuildingsUpdate/saved-scene-" + (apply ? "install" : "preview") + ".txt", Log);
            foreach (var line in Log) Debug.Log("SIDNEY_BUILDINGS_UPDATE " + line);
            return !failed;
        }

        /// <summary>The kits the meta marks as venues ("venue": true: the Arcade, the Restaurant, the Bank...): their own
        /// producers place them, and the saved-scene install never takes one off a lot.</summary>
        static HashSet<string> VenueKitIds()
        {
            var ids = new HashSet<string>();
            var ta = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Sidney/Resources/sidney_buildings_meta.json");
            if (!ta) return ids;
            foreach (var kv in (Dictionary<string, object>)SidneyJson.Parse(ta.text))
                if (kv.Value is Dictionary<string, object> m && m.TryGetValue("venue", out var venue) && venue is bool isVenue && isVenue) ids.Add(kv.Key);
            return ids;
        }

        /// <summary>The saved-scene install's cut, as Buildings cuts a lot: a triangle of the merged old buildings (or of the
        /// storefront glass split from them) that lies wholly in one of the lots, and that no old building which stays owns,
        /// goes; one that only reaches into a lot is clipped at the lot edge with the same Clipper, keeping what lies outside
        /// and what a protected building owns.  Meshes go to Generated/BuildingsUpdate; the chunk's mesh collision follows.
        /// Idempotent: a triangle counts as reaching in only if it crosses the edge by more than 5 mm, so the pieces a first
        /// run left on the edge are never clipped again, and an emptied lot cuts nothing.</summary>
        static int CutUpdateLots(Transform townRoot, List<Lot> lots, LotPlan plan, bool apply)
        {
            if (lots.Count == 0) return 0;
            const string dir = "Assets/Sidney/Town/Generated/BuildingsUpdate";
            if (apply) Directory.CreateDirectory(dir);
            // the lots 5 mm smaller on every side: only a triangle that reaches past that is clipped (against the real edge)
            var probe = lots.Select(l => { var p = new Lot { c = l.c, s = new Vector3(l.s.x - 0.01f, l.s.y, l.s.z - 0.01f), yaw = l.yaw, frontPad = l.frontPad - 0.005f }; p.Bound(); return p; }).ToList();
            int cut = 0, clipped = 0;
            var touching = new List<Lot>();
            foreach (var mf in townRoot.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name.StartsWith("Buildings_", StringComparison.Ordinal) || m.name == "Clear storefront glazing"))
            {
                var src = mf.sharedMesh; if (!src || !src.isReadable) continue;
                var v = src.vertices; var l2w = mf.transform.localToWorldMatrix; var w2l = l2w.inverse;
                var clip = new Clipper(src, plan.Protected);
                var subs = new List<List<int>>(); int beforeCut = cut, beforeClip = clipped;
                for (int sm = 0; sm < src.subMeshCount; sm++)
                {
                    var tri = src.GetTriangles(sm); var keep = new List<int>(tri.Length);
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        var a = l2w.MultiplyPoint3x4(v[tri[t]]); var b = l2w.MultiplyPoint3x4(v[tri[t + 1]]); var c = l2w.MultiplyPoint3x4(v[tri[t + 2]]);
                        touching.Clear();
                        for (int i = 0; i < lots.Count; i++) if (Clipper.Touches(probe[i], a, b, c)) touching.Add(lots[i]);
                        if (touching.Count == 0) { keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]); continue; }
                        var cen = (a + b + c) / 3f;
                        // wholly inside one lot and clear of anything protected: it goes
                        if (touching.Count == 1 && LotPlan.InLot(touching[0], a) && LotPlan.InLot(touching[0], b) && LotPlan.InLot(touching[0], c)
                            && !plan.Protected(a) && !plan.Protected(b) && !plan.Protected(c) && !plan.Protected(cen)) { cut++; continue; }
                        if (touching.Count == 1 && plan.Protected(a) && plan.Protected(b) && plan.Protected(c) && plan.Protected(cen)) { keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]); continue; }
                        // reaches into a lot (or several): clip, keep what lies outside them and what a protected building owns
                        clip.Keep(tri[t], tri[t + 1], tri[t + 2], touching, l2w, w2l, keep); clipped++;
                    }
                    subs.Add(keep);
                }
                if (cut == beforeCut && clipped == beforeClip) continue;
                string owner = mf.name == "Clear storefront glazing" && mf.transform.parent ? mf.transform.parent.name + "_glazing" : mf.name;
                Log.Add((apply ? "cut " : "would cut ") + (cut - beforeCut) + " triangles from " + owner + " (" + src.name + ") and clip " + (clipped - beforeClip) + " at the lot edges");
                if (!apply) continue;
                var dst = UnityEngine.Object.Instantiate(src);
                clip.Apply(dst);
                for (int sm = 0; sm < subs.Count; sm++) dst.SetTriangles(subs[sm], sm);
                string path = dir + "/" + owner + "_update.asset";
                dst.name = owner + "_update"; dst.RecalculateBounds();
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing) { EditorUtility.CopySerialized(dst, existing); existing.name = owner + "_update"; UnityEngine.Object.DestroyImmediate(dst); dst = existing; }
                else AssetDatabase.CreateAsset(dst, path);
                EditorUtility.SetDirty(dst);
                mf.sharedMesh = dst;
                var mc = mf.GetComponent<MeshCollider>(); if (mc) mc.sharedMesh = dst;
            }
            return cut;
        }

        /// <summary>The lots of the shops the layout hands to a named venue (a shop POI with "venue": its kit id): the old
        /// building's shell (the POI's footprint plus its walls, 0.55 m each side) and its awning and fascia in front.</summary>
        static List<Lot> VenueLots(Dictionary<string, object> layout) =>
            layout.L("pois").Cast<Dictionary<string, object>>().Where(p => p.S("kind") == "shop" && p.Has("venue") && p.Has("inside") && p.Has("size")).Select(p =>
            {
                var sz = p.L("size");
                return new Lot { c = p.V3("inside"), s = new Vector3((float)(double)sz[0] + 1.1f, 20f, (float)(double)sz[1] + 1.1f), yaw = p.F("yaw") + 180f, want = "venue", frontPad = 1.6f, venue = true,
                    eave = p.Has("eaveCut") ? p.F("eaveCut") : 0, airY = p.Has("eaveMinY") ? p.F("eaveMinY") : 0 };
            }).ToList();

        /// <summary>The same cut on the saved scene (no rebuild): every triangle of the merged old buildings (and the clear
        /// storefront glass split from them) that lies in a venue lot goes.  Idempotent: once the lot is empty nothing
        /// changes.  Meshes go to Generated/Venues.</summary>
        public static int CutVenueLots(Transform townRoot)
        {
            var lots = VenueLots(SidneyTownBuilder.Layout); if (lots.Count == 0) return 0;
            foreach (var l in lots) l.Bound();
            bool In(Lot l, Vector3 p)
            {
                var q = Quaternion.Euler(0, -l.yaw, 0) * (p - l.c);
                return Mathf.Abs(q.x) < l.s.x / 2 + 0.05f && q.z > -l.s.z / 2 - 0.05f && q.z < l.s.z / 2 + l.frontPad;
            }
            // a venue whose data gives "eaveCut": the old roof and fascia that overhang past its lot also go, when they lie wholly in the
            // air (from "eaveMinY" up) and the triangle's centre is inside the lot, so a neighbour's own trim past the line is never touched
            var eaveLots = lots.Where(l => l.eave > 0).ToList();
            const string dir = "Assets/Sidney/Town/Generated/Venues";
            Directory.CreateDirectory(dir);
            int cut = 0;
            foreach (var mf in townRoot.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name.StartsWith("Buildings_") || m.name == "Clear storefront glazing"))
            {
                var src = mf.sharedMesh; if (!src || !src.isReadable) continue;
                var w = mf.transform.localToWorldMatrix; var v = src.vertices;
                Mesh dst = null; int before = cut;
                for (int sm = 0; sm < src.subMeshCount; sm++)
                {
                    var tri = src.GetTriangles(sm); var keep = new List<int>(tri.Length);
                    for (int t = 0; t < tri.Length; t += 3)
                    {
                        var a = w.MultiplyPoint3x4(v[tri[t]]); var b = w.MultiplyPoint3x4(v[tri[t + 1]]); var c = w.MultiplyPoint3x4(v[tri[t + 2]]);
                        if (lots.Any(l => In(l, a) && In(l, b) && In(l, c))
                            || (eaveLots.Count > 0 && eaveLots.Any(l => In(l, (a + b + c) / 3f) && InEave(l, a) && InEave(l, b) && InEave(l, c)))) { cut++; continue; }
                        keep.Add(tri[t]); keep.Add(tri[t + 1]); keep.Add(tri[t + 2]);
                    }
                    if (keep.Count == tri.Length) continue;
                    if (!dst) dst = UnityEngine.Object.Instantiate(src);
                    dst.SetTriangles(keep, sm);
                }
                if (!dst) continue;
                string owner = mf.name == "Clear storefront glazing" && mf.transform.parent ? mf.transform.parent.name + "_glazing" : mf.name;
                string path = dir + "/" + owner + "_venues.asset";
                dst.name = owner + "_venues"; dst.RecalculateBounds();
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing) { EditorUtility.CopySerialized(dst, existing); existing.name = owner + "_venues"; UnityEngine.Object.DestroyImmediate(dst); dst = existing; }
                else AssetDatabase.CreateAsset(dst, path);
                EditorUtility.SetDirty(dst);
                mf.sharedMesh = dst;
                var mc = mf.GetComponent<MeshCollider>(); if (mc) mc.sharedMesh = dst;
                Log.Add("venue lots: cut " + (cut - before) + " triangles from " + mf.name + " (" + path + ")");
            }
            return cut;
        }

        // ------------------------------------------------------------ neighbours never interpenetrate
        /// <summary>An oriented rectangle on the ground.</summary>
        struct Obb
        {
            public Vector2 c, u, v; public float hu, hv;
            public static Obb Of(Transform t, Bounds local)
            {
                var s = t.lossyScale; var right = t.right; var fwd = t.forward;
                var o = new Obb { u = new Vector2(right.x, right.z).normalized, v = new Vector2(fwd.x, fwd.z).normalized, hu = local.extents.x * s.x, hv = local.extents.z * s.z };
                var cw = t.position + right * (local.center.x * s.x) + fwd * (local.center.z * s.z);
                o.c = new Vector2(cw.x, cw.z);
                return o;
            }
            public static Obb Of(Box b)
            {
                var r = Quaternion.Euler(0, b.yaw, 0);
                var right = r * Vector3.right; var fwd = r * Vector3.forward;
                return new Obb { c = new Vector2(b.c.x, b.c.z), u = new Vector2(right.x, right.z), v = new Vector2(fwd.x, fwd.z), hu = b.s.x / 2, hv = b.s.z / 2 };
            }
            public bool Contains(Vector3 p) { var d = new Vector2(p.x, p.z) - c; return Mathf.Abs(Vector2.Dot(d, u)) < hu && Mathf.Abs(Vector2.Dot(d, v)) < hv; }
            float Radius(Vector2 n) => hu * Mathf.Abs(Vector2.Dot(u, n)) + hv * Mathf.Abs(Vector2.Dot(v, n));
            /// <summary>Overlap depth along the axis of least overlap (0 = apart); axis points from this towards b.</summary>
            public float Penetration(Obb b, out Vector2 axis)
            {
                float best = float.MaxValue; axis = Vector2.zero;
                foreach (var n in new[] { u, v, b.u, b.v })
                {
                    float d = Vector2.Dot(b.c - c, n), o = Radius(n) + b.Radius(n) - Mathf.Abs(d);
                    if (o <= 0) return 0;
                    if (o < best) { best = o; axis = d >= 0 ? n : -n; }
                }
                return best;
            }
        }

        /// <summary>Kit buildings whose meshes overlap another kit building by at least <paramref name="min"/> metres on the
        /// ground plane (validation): (description, depth) pairs.</summary>
        public static List<(string what, float depth)> Overlaps(Transform root, float min)
        {
            var list = new List<(Transform t, Obb o)>();
            foreach (var parentName in new[] { "Storybook buildings", "Cozy buildings" })
            {
                var p = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == parentName); if (!p) continue;
                foreach (Transform b in p)
                    if (b.gameObject.activeSelf && b.name.StartsWith("cozy_", StringComparison.Ordinal) && !b.name.StartsWith("cozy_far", StringComparison.Ordinal))
                        list.Add((b, Obb.Of(b, LocalExtent(b))));
            }
            var res = new List<(string, float)>();
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                {
                    if ((list[i].o.c - list[j].o.c).sqrMagnitude > 45 * 45) continue;
                    float pen = list[i].o.Penetration(list[j].o, out _);
                    if (pen >= min) res.Add((list[i].t.name + " " + list[i].t.position.ToString("F1") + " x " + list[j].t.name + " " + list[j].t.position.ToString("F1"), pen));
                }
            return res;
        }

        sealed class Item { public Transform t; public Bounds ext; public Vector3 s0; public float needL, needR, needF, needB; }

        /// <summary>Kit buildings (rebuilt lots and the cozy-town rows alike) whose meshes run into a neighbour or an old
        /// building that stays are narrowed (or made shallower) about their own pivot until they only touch: each pair
        /// shares the overlap, an old building does not move. Never below 85% of the placed size; heights are kept.</summary>
        static void Separate(Transform root, List<Box> fixedBoxes, HashSet<string> named)
        {
            var items = new List<Item>();
            var walls = fixedBoxes.Where(b => b.s.y >= 3.5f).Select(Obb.Of).ToList();     // buildings, not garden walls the eaves pass over
            foreach (var parentName in new[] { "Storybook buildings", "Cozy buildings" })
            {
                var p = root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == parentName); if (!p) continue;
                foreach (Transform b in p)
                    if (b.gameObject.activeSelf && b.name.StartsWith("cozy_", StringComparison.Ordinal) && !b.name.StartsWith("cozy_far", StringComparison.Ordinal))
                    {
                        // a named design keeps its approved size: it stands firm like an old building and its neighbours give way.
                        // So does a decorative storefront: it is already far smaller than the lot it stands on.
                        if (named.Contains(b.name) || b.GetComponent<SidDecorativeFacade>()) walls.Add(Obb.Of(b, LocalExtent(b)));
                        else items.Add(new Item { t = b, ext = LocalExtent(b), s0 = b.localScale });
                    }
            }
            int pairs = 0, shrunk = 0;
            void Need(Item it, Vector2 towards, float amount)
            {
                var r = it.t.right; var f = it.t.forward;
                float lx = Vector2.Dot(towards, new Vector2(r.x, r.z)), lz = Vector2.Dot(towards, new Vector2(f.x, f.z));
                if (Mathf.Abs(lx) >= Mathf.Abs(lz)) { if (lx > 0) it.needR = Mathf.Max(it.needR, amount); else it.needL = Mathf.Max(it.needL, amount); }
                else if (lz > 0) it.needF = Mathf.Max(it.needF, amount); else it.needB = Mathf.Max(it.needB, amount);
            }
            for (int round = 0; round < 6; round++)
            {
                pairs = 0;
                foreach (var it in items) it.needL = it.needR = it.needF = it.needB = 0;
                var boxes = items.Select(it => Obb.Of(it.t, it.ext)).ToList();
                for (int i = 0; i < items.Count; i++)
                {
                    for (int j = i + 1; j < items.Count; j++)
                    {
                        if ((boxes[i].c - boxes[j].c).sqrMagnitude > 45 * 45) continue;
                        float pen = boxes[i].Penetration(boxes[j], out var axis);
                        if (pen < 0.02f) continue;
                        pairs++;
                        Need(items[i], axis, pen / 2 + 0.02f); Need(items[j], -axis, pen / 2 + 0.02f);
                    }
                    foreach (var w in walls)
                    {
                        if ((boxes[i].c - w.c).sqrMagnitude > 45 * 45) continue;
                        float pen = boxes[i].Penetration(w, out var axis);
                        if (pen < 0.02f) continue;
                        pairs++;
                        Need(items[i], axis, pen + 0.03f);
                    }
                }
                if (pairs == 0) break;
                foreach (var it in items)
                {
                    if (it.needL + it.needR + it.needF + it.needB <= 0) continue;
                    var s = it.t.localScale;
                    float kx = 1, kz = 1;
                    if (it.needR > 0) kx = Mathf.Min(kx, 1 - it.needR / Mathf.Max(0.3f, it.ext.max.x * s.x));
                    if (it.needL > 0) kx = Mathf.Min(kx, 1 - it.needL / Mathf.Max(0.3f, -it.ext.min.x * s.x));
                    if (it.needF > 0) kz = Mathf.Min(kz, 1 - it.needF / Mathf.Max(0.3f, it.ext.max.z * s.z));
                    if (it.needB > 0) kz = Mathf.Min(kz, 1 - it.needB / Mathf.Max(0.3f, -it.ext.min.z * s.z));
                    var ns = new Vector3(Mathf.Max(it.s0.x * 0.85f, s.x * kx), s.y, Mathf.Max(it.s0.z * 0.85f, s.z * kz));
                    if ((ns - s).sqrMagnitude < 1e-8f) continue;
                    it.t.localScale = ns; shrunk++;
                }
            }
            var left = new List<string>();
            {
                var boxes = items.Select(it => Obb.Of(it.t, it.ext)).ToList();
                for (int i = 0; i < items.Count; i++)
                {
                    for (int j = i + 1; j < items.Count; j++)
                    {
                        float pen = (boxes[i].c - boxes[j].c).sqrMagnitude > 45 * 45 ? 0 : boxes[i].Penetration(boxes[j], out _);
                        if (pen >= 0.05f) left.Add(items[i].t.name + " " + items[i].t.position.ToString("F1") + " x " + items[j].t.name + " " + items[j].t.position.ToString("F1") + " by " + pen.ToString("F2") + " m");
                    }
                    foreach (var w in walls)
                    {
                        float pen = (boxes[i].c - w.c).sqrMagnitude > 45 * 45 ? 0 : boxes[i].Penetration(w, out _);
                        if (pen >= 0.05f) left.Add(items[i].t.name + " " + items[i].t.position.ToString("F1") + " x old building at " + w.c.ToString("F1") + " by " + pen.ToString("F2") + " m");
                    }
                }
            }
            Physics.SyncTransforms();
            Log.Add("separated kit buildings: " + items.Count + " checked, " + shrunk + " narrowed; " + left.Count + " overlaps left (would need more than 15%)");
            foreach (var l in left.Take(30)) Log.Add("REVIEW overlap " + l);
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
        /// <summary>Clips old chunk triangles against the replaced lots (Sutherland-Hodgman against each lot's four sides,
        /// in the lot's own frame) and keeps the pieces outside them, plus any piece a protected building owns.
        /// Update 2.0: a triangle is clipped against every lot it touches in turn (a big roof plane can span two), and
        /// "touches" is an exact triangle/rectangle test rather than "one of its corners is inside".
        /// New vertices interpolate every channel.</summary>
        sealed class Clipper
        {
            struct V { public Vector3 p, n; public Vector4 t; public Color c; public Vector4[] uv; }
            readonly Vector3[] pos, nrm; readonly Vector4[] tan; readonly Color[] col; readonly List<Vector4>[] uvs = new List<Vector4>[4];
            readonly List<V> added = new List<V>(); readonly int baseCount; readonly Func<Vector3, bool> isProtected;
            public Clipper(Mesh m, Func<Vector3, bool> keepInside)
            {
                isProtected = keepInside; pos = m.vertices; nrm = m.normals; tan = m.tangents; col = m.colors; baseCount = pos.Length;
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
            // signed distance outside one side of a lot's cut rectangle (> 0 = outside), in the lot's frame
            static float D(Lot lot, Vector3 p, int side)
            {
                var q = Quaternion.Euler(0, -lot.yaw, 0) * (p - lot.c);
                switch (side)
                {
                    case 0: return q.x - (lot.s.x / 2 + 0.6f);
                    case 1: return -q.x - (lot.s.x / 2 + 0.6f);
                    case 2: return -q.z - (lot.s.z / 2 + 0.6f);
                    default: return q.z - (lot.s.z / 2 + lot.frontPad);
                }
            }
            /// <summary>Does triangle (a, b, c) overlap the lot's cut rectangle on the ground plane? (separating axes)</summary>
            public static bool Touches(Lot lot, Vector3 a, Vector3 b, Vector3 c)
            {
                if (Mathf.Max(a.x, b.x, c.x) < lot.box.xMin || Mathf.Min(a.x, b.x, c.x) > lot.box.xMax || Mathf.Max(a.z, b.z, c.z) < lot.box.yMin || Mathf.Min(a.z, b.z, c.z) > lot.box.yMax) return false;
                var r = Quaternion.Euler(0, -lot.yaw, 0);
                var p = new[] { r * (a - lot.c), r * (b - lot.c), r * (c - lot.c) };
                float x0 = -lot.s.x / 2 - 0.6f, x1 = lot.s.x / 2 + 0.6f, z0 = -lot.s.z / 2 - 0.6f, z1 = lot.s.z / 2 + lot.frontPad;
                if (Mathf.Max(p[0].x, p[1].x, p[2].x) <= x0 || Mathf.Min(p[0].x, p[1].x, p[2].x) >= x1 || Mathf.Max(p[0].z, p[1].z, p[2].z) <= z0 || Mathf.Min(p[0].z, p[1].z, p[2].z) >= z1) return false;
                for (int e = 0; e < 3; e++)
                {
                    var d = p[(e + 1) % 3] - p[e]; var n = new Vector2(-d.z, d.x); if (n.sqrMagnitude < 1e-10f) continue;
                    float t0 = float.MaxValue, t1 = float.MinValue;
                    foreach (var q in p) { float s = n.x * q.x + n.y * q.z; t0 = Mathf.Min(t0, s); t1 = Mathf.Max(t1, s); }
                    float r0 = float.MaxValue, r1 = float.MinValue;
                    foreach (var cx in new[] { x0, x1 }) foreach (var cz in new[] { z0, z1 }) { float s = n.x * cx + n.y * cz; r0 = Mathf.Min(r0, s); r1 = Mathf.Max(r1, s); }
                    if (t1 <= r0 || r1 <= t0) return false;
                }
                return true;
            }
            /// <summary>Splits a convex polygon by a lot: the parts outside go to <paramref name="outside"/>, the part inside is returned.</summary>
            static List<V> Split(List<V> poly, Lot lot, List<List<V>> outside)
            {
                var inside = poly;
                for (int side = 0; side < 4 && inside.Count >= 3; side++)
                {
                    var keepIn = new List<V>(); var outPart = new List<V>();
                    for (int i = 0; i < inside.Count; i++)
                    {
                        var p = inside[i]; var q = inside[(i + 1) % inside.Count];
                        float dp = D(lot, p.p, side), dq = D(lot, q.p, side);
                        if (dp <= 0) keepIn.Add(p); else outPart.Add(p);
                        if ((dp <= 0) != (dq <= 0)) { var x = Lerp(p, q, dp / (dp - dq)); keepIn.Add(x); outPart.Add(x); }
                    }
                    if (outPart.Count >= 3) outside.Add(outPart);
                    inside = keepIn;
                }
                return inside;
            }
            /// <summary>Emits the parts of triangle (a, b, c) that lie outside every lot in <paramref name="lots"/>, or inside one
            /// but owned by a protected building (shop interiors, old buildings that stay), into <paramref name="keep"/>.</summary>
            public void Keep(int a, int b, int c, List<Lot> lots, Matrix4x4 l2w, Matrix4x4 w2l, List<int> keep)
            {
                var pieces = new List<List<V>> { new List<V> { Get(a, l2w), Get(b, l2w), Get(c, l2w) } };
                foreach (var lot in lots)
                {
                    var next = new List<List<V>>();
                    foreach (var poly in pieces)
                    {
                        var inside = Split(poly, lot, next);
                        if (inside.Count < 3) continue;
                        var cen = Vector3.zero; foreach (var v in inside) cen += v.p; cen /= inside.Count;
                        if (isProtected(cen)) next.Add(inside);
                    }
                    pieces = next;
                }
                foreach (var poly in pieces) Emit(poly, w2l, keep);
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
