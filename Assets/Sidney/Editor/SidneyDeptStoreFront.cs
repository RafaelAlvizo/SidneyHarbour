using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using SidneyHarbor.Game;
using Object = UnityEngine.Object;

namespace SidneyHarbor.EditorTools
{
    /// <summary>The department store's building and street front (see SidneyDeptStore.cs).  The building's own space: origin at the
    /// middle of the front wall on the ground, +z out of the front (towards Beacon Avenue), the body at z -17.8 .. 0, x -15.6 .. 15.6.
    /// Plans are drawn in <c>u</c>, the viewer's right as you face the front (x = -u).  A two-storey store in the interior images'
    /// palette: a peach ground floor with six lit display windows (WIN-2: shallow displays, one per section, never a room) under
    /// awnings in the sections' colours with their names on the valances; a recessed glass entrance in the middle under a rounded
    /// terracotta canopy; a honey-wood sign band; a cream upper floor with six windows and flower boxes and, over the entrance, the
    /// store's own cloud sign; a white cornice and a raised parapet.  The side street (east, u &lt; 0) side has windows too: the
    /// gardening section's windows inside are on that wall (WIN-3).</summary>
    public static partial class SidneyPolish
    {
        const float DpW = 31.2f, DpD = 17.8f, DpGround = 5.1f, DpTop = 9.4f, DpRecess = 1.6f;
        static readonly float[][] DpBays = { new[] { -15.05f, -11.45f }, new[] { -10.9f, -7.3f }, new[] { -6.75f, -3.15f }, new[] { 3.15f, 6.75f }, new[] { 7.3f, 10.9f }, new[] { 11.45f, 15.05f } };
        static readonly string[] DpBaySection = { "gardening", "cleaning", "grocery", "appliances", "furniture", "furniture" };
        static readonly string[] DpBayLabel = { "Gardening", "Cleaning", "Grocery", "Appliances", "Furniture", "Bedroom" };
        static readonly Color DpPeach = H("#F2CFAA"), DpCream = H("#F8E9D2"), DpWhite = H("#FFF8EC"), DpHoney = H("#D49A57"), DpHoneyDk = H("#B47A3C"),
            DpTerra = H("#D06A35"), DpTerraDk = H("#A9532A"), DpStone = H("#D8C6AE"), DpRoofC = H("#8C8780"), DpGlassC = H("#BFD8E2");

        /// <summary>The canopy's outline (x, z) from the wall on one side round the rounded front to the wall on the other: 7 m wide
        /// at the wall, 3.5 m at the front, 1.75 m deep, its sides quarter-ellipses.  <paramref name="off"/> moves it outwards (or
        /// inwards when negative) along the outline's normals; the wall ends stay on the wall (z 0).</summary>
        static List<Vector2> DpCanopyLine(float off)
        {
            const int n = 16; const float cw = 3.5f, cd = 1.75f;
            var right = new List<Vector2>();
            for (int i = 0; i <= n; i++)
            {
                float t = (float)i / n, a = t * Mathf.PI * 0.5f;          // even steps in angle round the quarter-ellipse
                right.Add(new Vector2(cw * 0.5f + cw * 0.5f * Mathf.Cos(a), cd * Mathf.Sin(a)));
            }
            var line = new List<Vector2>(right);
            for (int i = right.Count - 1; i >= 0; i--) line.Add(new Vector2(-right[i].x, right[i].y));
            var outl = new List<Vector2>();
            for (int i = 0; i < line.Count; i++)
            {
                var a = line[Mathf.Max(0, i - 1)]; var b = line[Mathf.Min(line.Count - 1, i + 1)];
                var d = (b - a).normalized; var nrm = new Vector2(d.y, -d.x);          // outward: the line runs anticlockwise seen from above
                if (Vector2.Dot(nrm, line[i]) < 0) nrm = -nrm;
                var p = line[i] + nrm * off;
                if (i == 0 || i == line.Count - 1) p = new Vector2(line[i].x + Mathf.Sign(line[i].x) * off, 0f);
                outl.Add(p);
            }
            return outl;
        }

        /// <summary>A closed slab between y0 and y1 over a convex outline (x, z).</summary>
        static void DpPrism(MB mb, List<Vector2> o, float y0, float y1, Color col)
        {
            mb.Poly(o.Select(p => new Vector3(p.x, y1, p.y)).ToList(), Vector3.up, col);
            mb.Poly(o.Select(p => new Vector3(p.x, y0, p.y)).ToList(), Vector3.down, col);
            var ctr = new Vector3(o.Average(p => p.x), 0, o.Average(p => p.y));
            for (int i = 0; i < o.Count; i++)
            {
                var a = o[i]; var b = o[(i + 1) % o.Count];
                var nrm = new Vector3(b.y - a.y, 0, -(b.x - a.x)); var mid = new Vector3((a.x + b.x) / 2, 0, (a.y + b.y) / 2);
                if (Vector3.Dot(nrm, mid - ctr) < 0) nrm = -nrm;
                mb.Poly(new[] { new Vector3(a.x, y0, a.y), new Vector3(b.x, y0, b.y), new Vector3(b.x, y1, b.y), new Vector3(a.x, y1, a.y) }, nrm, col);
            }
        }

        /// <summary>A band between two parallel open lines (outer, inner) from y0 to y1: its outside, inside, top and bottom.</summary>
        static void DpBand(MB mb, List<Vector2> outer, List<Vector2> inner, float y0, float y1, Color col)
        {
            for (int i = 0; i < outer.Count - 1; i++)
            {
                var a = outer[i]; var b = outer[i + 1]; var c = inner[i]; var d = inner[i + 1];
                var outN = new Vector3(((a + b) - (c + d)).x, 0, ((a + b) - (c + d)).y);
                mb.Poly(new[] { new Vector3(a.x, y0, a.y), new Vector3(b.x, y0, b.y), new Vector3(b.x, y1, b.y), new Vector3(a.x, y1, a.y) }, outN, col);
                mb.Poly(new[] { new Vector3(c.x, y0, c.y), new Vector3(d.x, y0, d.y), new Vector3(d.x, y1, d.y), new Vector3(c.x, y1, c.y) }, -outN, col);
                mb.Poly(new[] { new Vector3(a.x, y1, a.y), new Vector3(b.x, y1, b.y), new Vector3(d.x, y1, d.y), new Vector3(c.x, y1, c.y) }, Vector3.up, col);
                mb.Poly(new[] { new Vector3(a.x, y0, a.y), new Vector3(b.x, y0, b.y), new Vector3(d.x, y0, d.y), new Vector3(c.x, y0, c.y) }, Vector3.down, col);
            }
        }

        static Color DpSectionColor(string id) { var s = SidDeptCatalog.Get(id); return s != null ? s.color : DpTerra; }

        static Transform DpBuilding(Matrix4x4 F)
        {
            var town = SidneyTownBuilder.Root;
            var cozy = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Cozy buildings");
            if (!cozy) { cozy = new GameObject("Cozy buildings").transform; cozy.SetParent(town); }
            foreach (var old in cozy.Cast<Transform>().Where(t => t.name == DpKit).ToList()) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(DpKit);
            go.transform.SetParent(cozy, false);
            go.transform.SetPositionAndRotation(F.GetColumn(3), F.rotation); go.transform.localScale = Vector3.one;
            var B = Matrix4x4.TRS(go.transform.position, go.transform.rotation, Vector3.one);
            DpExterior(go.transform, B);
            // collision: the two wings either side of the entrance (behind the display glass), the entrance bay behind its recess
            float hx = DpW / 2, ht = DpTop + 1.1f;
            foreach (var s in new[] { -1f, 1f })
            {
                var c = go.AddComponent<BoxCollider>(); c.center = new Vector3(s * (2.6f + (hx - 2.6f) / 2), ht / 2, -(DpD - 0.15f) / 2 - 0.15f); c.size = new Vector3(hx - 2.6f, ht, DpD - 0.15f);
            }
            var mid = go.AddComponent<BoxCollider>(); mid.center = new Vector3(0, ht / 2, -(DpD + DpRecess) / 2); mid.size = new Vector3(5.2f, ht, DpD - DpRecess);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
            DpLog.Add("venue building " + DpKit + " at " + go.transform.position.ToString("F2"));
            return go.transform;
        }

        static void DpExterior(Transform b, Matrix4x4 B)
        {
            float hx = DpW / 2, D = DpD, G = DpGround, TOP = DpTop, RC = DpRecess;
            var wm = new MB(); var tm = new MB(); var am = new MB(); var gm = new MB(); var rm = new MB(); var fm = new MB();
            void RU(MB mb, float u0, float u1, float y0, float y1, float z0, float z1, Color c) => LR(mb, -u1, -u0, y0, y1, z0, z1, c);
            var openings = DpBays.Select(o => new[] { o[0], o[1] }).ToList();

            // ---- the body: the side and back walls, the roof slab behind the parapet
            foreach (var s in new[] { -1f, 1f })
            {
                float x0 = s > 0 ? hx - 0.4f : -hx, x1 = s > 0 ? hx : -hx + 0.4f;
                LR(wm, x0, x1, 0f, 0.4f, -D, 0f, DpStone);
                LR(wm, x0, x1, 0.4f, G, -D, -0.4f, DpPeach); LR(wm, x0, x1, G, TOP + 1.1f, -D, -0.4f, DpCream);
            }
            LR(wm, -hx, hx, 0f, 0.4f, -D, -D + 0.4f, DpStone); LR(wm, -hx, hx, 0.4f, G, -D, -D + 0.4f, DpPeach); LR(wm, -hx, hx, G, TOP + 1.1f, -D, -D + 0.4f, DpCream);
            LR(rm, -hx + 0.4f, hx - 0.4f, TOP + 0.3f, TOP + 0.4f, -D + 0.4f, -0.4f, DpRoofC);
            LR(rm, -6f, -3.6f, TOP + 0.4f, TOP + 1.3f, -12f, -9.5f, H("#B9B5AE")); LR(rm, 4f, 6.5f, TOP + 0.4f, TOP + 1.1f, -8f, -6f, H("#B9B5AE"));
            // the sign band and the cornices round the sides and the back too
            foreach (var s in new[] { -1f, 1f })
            {
                float xo = s * (hx + 0.06f);
                LR(tm, Mathf.Min(xo, s * hx), Mathf.Max(xo, s * hx), G - 0.6f, G, -D, 0.02f, DpHoney);
                LR(tm, Mathf.Min(s * (hx + 0.25f), s * hx), Mathf.Max(s * (hx + 0.25f), s * hx), TOP, TOP + 0.4f, -D - 0.25f, 0.3f, DpWhite);
                LR(tm, Mathf.Min(s * (hx + 0.12f), s * hx), Mathf.Max(s * (hx + 0.12f), s * hx), TOP + 1.0f, TOP + 1.15f, -D - 0.12f, 0.15f, DpWhite);
            }
            LR(tm, -hx - 0.25f, hx + 0.25f, TOP, TOP + 0.4f, -D - 0.25f, -D, DpWhite);
            LR(tm, -hx, hx, G - 0.6f, G, -D - 0.06f, -D, DpHoney);
            // side and back windows (upper floor everywhere; the ground floor on the side street, where the gardening windows are)
            var winM = new List<Matrix4x4>();
            foreach (var z in new[] { -3.5f, -8.0f, -12.5f, -16.0f })
            {
                winM.Add(Matrix4x4.TRS(new Vector3(hx, 0, z), Quaternion.Euler(0, 90, 0), Vector3.one));
                winM.Add(Matrix4x4.TRS(new Vector3(-hx, 0, z), Quaternion.Euler(0, -90, 0), Vector3.one));
            }
            foreach (var x in new[] { -11f, -5.5f, 5.5f, 11f }) winM.Add(Matrix4x4.TRS(new Vector3(x, 0, -D), Quaternion.Euler(0, 180, 0), Vector3.one));
            var upperPanes = new List<(Vector3 c, Vector3 n, float w, float h)>();
            foreach (var M in winM)
            {
                DpWindowFrame(wm, M, 0, 6.2f, 1.1f, 2.4f, DpHoney);
                upperPanes.Add((M.MultiplyPoint3x4(new Vector3(0, 7.4f, 0.03f)), M.rotation * Vector3.forward, 2.0f, 2.2f));
            }
            foreach (var z in new[] { -4.5f, -10.5f, -16.0f })        // the side street's ground-floor windows (the gardening section's)
            {
                var M = Matrix4x4.TRS(new Vector3(hx, 0, z + 0.8f), Quaternion.Euler(0, 90, 0), Vector3.one);
                DpWindowFrame(wm, M, 0, 1.2f, 1.2f, 2.4f, DpHoney);
                upperPanes.Add((M.MultiplyPoint3x4(new Vector3(0, 2.4f, 0.03f)), M.rotation * Vector3.forward, 2.2f, 2.2f));
            }

            // ---- the front, ground floor: plinth, pilasters, the walls round the six display windows
            // the stone plinth stops either side of the entrance (the recess has its own step-free floor)
            RU(wm, -hx, -2.6f, 0f, 0.4f, -0.4f, 0.04f, DpStone); RU(wm, 2.6f, hx, 0f, 0.4f, -0.4f, 0.04f, DpStone);
            float prev = -hx;
            foreach (var o in openings.Concat(new[] { new[] { -2.6f, 2.6f } }).OrderBy(o => o[0]))
            {
                if (o[0] > prev + 0.001f) RU(wm, prev, o[0], 0.4f, G, -0.4f, 0f, DpPeach);           // the pilaster's wall
                prev = o[1];
            }
            RU(wm, prev, hx, 0.4f, G, -0.4f, 0f, DpPeach);
            foreach (var o in openings)
            {
                RU(wm, o[0], o[1], 0.4f, 0.62f, -0.4f, 0f, DpPeach);                                   // under the sill
                RU(wm, o[0] - 0.05f, o[1] + 0.05f, 0.62f, 0.75f, -0.25f, 0.14f, DpHoney);              // the sill
                RU(wm, o[0], o[1], 3.55f, G - 0.6f, -0.4f, 0f, DpPeach);                               // over the window
                // the honey frame round the glass, a transom bar
                RU(wm, o[0], o[0] + 0.12f, 0.75f, 3.55f, -0.2f, 0.02f, DpHoney); RU(wm, o[1] - 0.12f, o[1], 0.75f, 3.55f, -0.2f, 0.02f, DpHoney);
                RU(wm, o[0], o[1], 3.43f, 3.55f, -0.2f, 0.02f, DpHoney);
                RU(wm, o[0] + 0.12f, o[1] - 0.12f, 2.95f, 3.02f, -0.18f, -0.1f, DpHoney);
            }
            // pilasters: cream shafts proud of the wall, a stone base, capitals under the sign band; again on the upper floor
            var pilU = new List<float> { -15.325f, 15.325f, -11.175f, 11.175f, -7.025f, 7.025f, -2.875f, 2.875f };
            foreach (var pu in pilU)
            {
                RU(wm, pu - 0.3f, pu + 0.3f, 0f, 0.55f, 0f, 0.16f, DpStone);
                RU(wm, pu - 0.25f, pu + 0.25f, 0.55f, G - 0.75f, 0f, 0.12f, DpWhite);
                RU(wm, pu - 0.33f, pu + 0.33f, G - 0.75f, G - 0.6f, 0f, 0.18f, DpWhite);
                RU(wm, pu - 0.22f, pu + 0.22f, G + 0.1f, TOP - 0.1f, 0f, 0.1f, DpWhite);
                RU(wm, pu - 0.3f, pu + 0.3f, TOP - 0.25f, TOP, 0f, 0.15f, DpWhite);
            }
            // the sign band: honey boards between white mouldings across the whole front
            RU(tm, -hx, hx, G - 0.6f, G, 0f, 0.14f, DpHoney);
            RU(tm, -hx - 0.05f, hx + 0.05f, G - 0.66f, G - 0.58f, 0f, 0.2f, DpWhite); RU(tm, -hx - 0.05f, hx + 0.05f, G - 0.04f, G + 0.08f, 0f, 0.24f, DpWhite);
            for (float du = -hx + 0.3f; du < hx; du += 0.42f) RU(tm, du, du + 0.2f, G + 0.08f, G + 0.18f, 0f, 0.16f, DpWhite);    // dentils

            // ---- the entrance: a recess 1.6 m deep, glass doors and sidelights, a transom, the rounded terracotta canopy
            RU(wm, -2.6f, 2.6f, 4.0f, G - 0.6f, -0.4f, 0f, DpPeach);
            foreach (var s in new[] { -1f, 1f }) RU(wm, s > 0 ? 2.45f : -2.6f, s > 0 ? 2.6f : -2.45f, 0f, 4.0f, -RC, 0f, DpCream);     // the recess's side walls
            RU(wm, -2.6f, 2.6f, 3.9f, 4.0f, -RC, 0f, DpWhite);                                           // its ceiling
            RU(fm, -2.45f, 2.45f, 0.0f, 0.06f, -RC, 0.0f, H("#C9B497"));                                  // the step-free floor (stone)
            RU(wm, -2.45f, 2.45f, 3.2f, 3.9f, -RC - 0.2f, -RC, DpWhite);                                  // over the transom
            RU(wm, -2.45f, 2.45f, 0f, 0.15f, -RC - 0.2f, -RC + 0.02f, DpHoneyDk);
            foreach (var x in new[] { -2.45f, -1.15f, 1.15f, 2.45f }) RU(wm, x - 0.06f, x + 0.06f, 0f, 3.2f, -RC - 0.18f, -RC + 0.04f, DpHoney);   // mullions
            RU(wm, -2.45f, 2.45f, 2.75f, 2.85f, -RC - 0.18f, -RC + 0.04f, DpHoney);                        // the transom bar
            foreach (var s in new[] { -1f, 1f })
            {
                // the two door leaves: honey frames, long brass pulls
                float u0 = s > 0 ? 0.02f : -1.09f, u1 = s > 0 ? 1.09f : -0.02f;
                RU(wm, u0, u1, 0.15f, 0.32f, -RC - 0.1f, -RC - 0.02f, DpHoney); RU(wm, u0, u1, 2.6f, 2.75f, -RC - 0.1f, -RC - 0.02f, DpHoney);
                RU(wm, u0, u0 + 0.08f, 0.15f, 2.75f, -RC - 0.1f, -RC - 0.02f, DpHoney); RU(wm, u1 - 0.08f, u1, 0.15f, 2.75f, -RC - 0.1f, -RC - 0.02f, DpHoney);
                float pu = s * 0.18f; RU(wm, pu - 0.025f, pu + 0.025f, 0.9f, 1.9f, -RC - 0.02f, -RC + 0.05f, H("#C79A3B"));
            }
            // the canopy: a rounded slab from the wall (z 0) to z 1.75, 7 m wide; terracotta on top, a white rim and cream underside
            {
                // one smooth outline (no stacked slices: their shared faces flickered between white and terracotta): the terracotta
                // slab, the cream underside set in from it, and a white rim band running round the sides and the front
                float cy = 4.05f;
                var outline = DpCanopyLine(0f);
                DpPrism(am, outline, cy + 0.1f, cy + 0.26f, DpTerra);
                DpPrism(am, DpCanopyLine(-0.06f), cy + 0.02f, cy + 0.1f, DpCream);
                DpBand(am, DpCanopyLine(0.05f), DpCanopyLine(-0.05f), cy - 0.12f, cy + 0.3f, DpWhite);
                foreach (var s in new[] { -1f, 1f })                                                    // brass tie rods to the wall
                {
                    var a = new Vector3(-s * 2.8f, cy + 0.3f, 1.3f); var c = new Vector3(-s * 2.9f, G - 0.7f, 0.05f);
                    am.Box((a + c) / 2, new Vector3(0.04f, 0.04f, (c - a).magnitude), H("#C79A3B"), Quaternion.LookRotation(c - a));
                }
                for (int k = -1; k <= 1; k++) gm.Cyl(new Vector3(k * 1.6f, cy - 0.02f, 0.9f), 0.11f, 0.03f, Color.white, 12);
                gm.Cyl(new Vector3(0, 3.86f, -RC / 2), 0.11f, 0.03f, Color.white, 12);
            }

            // ---- the awnings over the six windows, in the sections' colours with white stripes, the name on the valance
            for (int k = 0; k < DpBays.Length; k++)
            {
                var o = DpBays[k]; var col = DpSectionColor(DpBaySection[k]); if (k == 5) col = Color.Lerp(col, Color.white, 0.18f);
                float cu = (o[0] + o[1]) / 2, wd = o[1] - o[0] - 0.05f; int ns = 9; float sw = wd / ns;
                float top = G - 0.68f, bot = 3.72f, zf = 1.1f, alen = Mathf.Sqrt(zf * zf + (top - bot) * (top - bot)), aang = Mathf.Atan2(top - bot, zf) * Mathf.Rad2Deg;
                for (int i = 0; i < ns; i++)
                {
                    float u = cu - wd / 2 + (i + 0.5f) * sw; var c = i % 2 == 0 ? col : DpWhite;
                    am.Box(PU(u, (top + bot) / 2, zf / 2), new Vector3(sw, 0.04f, alen), c, Quaternion.Euler(aang, 0, 0));
                }
                RU(am, cu - wd / 2, cu + wd / 2, bot - 0.32f, bot + 0.02f, zf - 0.03f, zf + 0.01f, col);           // the valance
                for (int i = 0; i < ns; i++) am.Cyl(PU(cu - wd / 2 + (i + 0.5f) * sw, bot - 0.32f, zf - 0.01f), sw * 0.5f, 0.02f, col, 10, Quaternion.Euler(90, 0, 0));
                foreach (var s in new[] { -1f, 1f }) am.Box(PU(cu + s * wd / 2, (top + bot) / 2 - 0.12f, zf / 2), new Vector3(0.03f, 0.3f, alen), col * 0.8f, Quaternion.Euler(aang, 0, 0));
                BkText(b, B, DpBayLabel[k], PU(cu, bot - 0.16f, zf + 0.02f), Vector3.forward, 0.2f, Color.white);
            }

            // ---- the upper floor: cream walls, six windows with honey frames and flower boxes, the store's cloud sign over the door
            RU(wm, -hx, hx, G, TOP, -0.4f, 0f, DpCream);
            foreach (var o in DpBays)
            {
                float cu = (o[0] + o[1]) / 2;
                var M = Matrix4x4.TRS(PU(cu, 0, 0f), Quaternion.identity, Vector3.one);
                DpWindowFrame(wm, M, 0, 6.0f, 1.15f, 2.6f, DpHoney);
                upperPanes.Add((M.MultiplyPoint3x4(new Vector3(0, 7.3f, 0.03f)), Vector3.forward, 2.1f, 2.4f));
                // a flower box with pink and white flowers and trailing green
                RU(fm, cu - 1.15f, cu + 1.15f, 5.7f, 5.95f, 0f, 0.32f, DpHoneyDk);
                for (int i = 0; i < 9; i++) fm.Sphere(PU(cu - 1.0f + i * 0.25f, 6.02f, 0.16f + ((i % 2) * 2 - 1) * 0.04f), 0.13f, H(i % 3 == 1 ? "#FFF6EA" : i % 3 == 2 ? "#F7C948" : "#F28DB2"), 7);
                for (int i = 0; i < 6; i++) fm.Sphere(PU(cu - 0.95f + i * 0.38f, 5.75f, 0.3f), 0.09f, H("#6FA55C"), 6, new Vector3(1, 1.6f, 1));
            }
            // the top: a white cornice with dentils, the parapet, a raised centre over the sign
            RU(tm, -hx - 0.25f, hx + 0.25f, TOP, TOP + 0.4f, 0f, 0.32f, DpWhite);
            for (float du = -hx; du < hx; du += 0.42f) RU(tm, du, du + 0.2f, TOP - 0.12f, TOP, 0f, 0.18f, DpWhite);
            RU(wm, -hx, hx, TOP + 0.4f, TOP + 1.0f, -0.4f, 0f, DpCream);
            RU(tm, -hx - 0.12f, hx + 0.12f, TOP + 1.0f, TOP + 1.15f, -0.5f, 0.15f, DpWhite);
            RU(wm, -4.4f, 4.4f, TOP + 1.0f, TOP + 2.0f, -0.4f, 0f, DpCream);
            LDisc(wm, 0, TOP + 2.0f, 4.4f, 0.9f, -0.4f, 0f, DpCream, 10);
            LDisc(tm, 0, TOP + 2.0f, 4.55f, 1.02f, -0.45f, -0.4f, DpWhite, 10);
            for (int i = 0; i < 10; i++) { float t = (i + 0.5f) / 10f; float yy = TOP + 2.0f + t * 1.0f, half = 4.55f * Mathf.Sqrt(Mathf.Max(0, 1 - t * t)); RU(tm, -half - 0.08f, -half + 0.08f, yy - 0.06f, yy + 0.06f, -0.4f, 0.12f, DpWhite); RU(tm, half - 0.08f, half + 0.08f, yy - 0.06f, yy + 0.06f, -0.4f, 0.12f, DpWhite); }
            foreach (var s in new[] { -1f, 1f }) RU(tm, s * 4.4f - 0.12f, s * 4.4f + 0.12f, TOP + 1.0f, TOP + 2.05f, -0.4f, 0.12f, DpWhite);
            // a round terracotta medallion with a gold star in the raised parapet
            {
                var mc = PU(0, TOP + 2.05f, 0.02f);
                fm.Cyl(mc, 0.42f, 0.08f, DpWhite, 20, Quaternion.Euler(90, 0, 0)); fm.Cyl(mc + new Vector3(0, 0, 0.05f), 0.34f, 0.06f, DpTerra, 20, Quaternion.Euler(90, 0, 0));
                for (int i = 0; i < 5; i++) { float a = i * Mathf.PI * 2 / 5 + Mathf.PI / 2; fm.Box(mc + new Vector3(Mathf.Cos(a) * 0.12f, Mathf.Sin(a) * 0.12f, 0.12f), new Vector3(0.1f, 0.24f, 0.03f), H("#F2C14E"), Quaternion.Euler(0, 0, a * Mathf.Rad2Deg - 90)); }
            }

            Emit(wm, "Department store walls", b, B); Emit(tm, "Department store trim", b, B); Emit(am, "Department store awnings and canopy", b, B);
            Emit(rm, "Department store roof", b, B); Emit(fm, "Department store flower boxes", b, B); Emit(gm, "Department store canopy lights", b, B, glow, false);
            // the windows' glass: the town's kit glass (lit at night) for the upper floor and the sides, clear glass for the entrance
            foreach (var p in upperPanes)
            {
                var c = Card(b, "Window glass", B.MultiplyPoint3x4(p.c), B.rotation * p.n, B.rotation * Vector3.up, p.w, p.h, dpWindow ? dpWindow : bkGlassMat);
                c.shadowCastingMode = ShadowCastingMode.Off;
            }
            foreach (var (u0, u1) in new[] { (-2.45f, -1.15f), (-1.09f, 1.09f), (1.15f, 2.45f) })
                Card(b, "Entrance glass", B.MultiplyPoint3x4(PU((u0 + u1) / 2, 1.55f, -RC - 0.06f)), B.rotation * Vector3.forward, B.rotation * Vector3.up, u1 - u0 - 0.1f, 2.6f, bkGlassMat).shadowCastingMode = ShadowCastingMode.Off;
            // the store's cloud sign over the canopy
            var signGo = DpModel("dept_sign_store", b, B.MultiplyPoint3x4(new Vector3(0, G + 0.45f, 0.12f)), B.rotation, 1.5f, false);
            if (signGo) { signGo.name = "Department store sign"; foreach (var r in signGo.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.Off; }
            DpLog.Add("exterior: peach and cream two storeys, 6 display windows under section-coloured awnings (" + string.Join(", ", DpBayLabel) + "), recessed glass entrance, terracotta canopy, sign band, 6 upper windows with flower boxes, cloud sign, cornice, raised parapet with medallion");
        }

        /// <summary>A window opening drawn on a wall: honey frame, sill, a centre mullion and a transom (M: the wall's frame, +z out).</summary>
        static void DpWindowFrame(MB mb, Matrix4x4 M, float cx, float y0, float hw, float h, Color frame)
        {
            BoxM(mb, M, new Vector3(cx - hw - 0.06f, y0 + h / 2, 0.06f), new Vector3(0.14f, h + 0.12f, 0.14f), frame);
            BoxM(mb, M, new Vector3(cx + hw + 0.06f, y0 + h / 2, 0.06f), new Vector3(0.14f, h + 0.12f, 0.14f), frame);
            BoxM(mb, M, new Vector3(cx, y0 + h + 0.06f, 0.06f), new Vector3(hw * 2 + 0.26f, 0.14f, 0.14f), frame);
            BoxM(mb, M, new Vector3(cx, y0 - 0.06f, 0.1f), new Vector3(hw * 2 + 0.4f, 0.12f, 0.22f), DpWhite);
            BoxM(mb, M, new Vector3(cx, y0 + h / 2, 0.06f), new Vector3(0.06f, h, 0.07f), frame);
            BoxM(mb, M, new Vector3(cx, y0 + h * 0.66f, 0.06f), new Vector3(hw * 2, 0.06f, 0.07f), frame);
        }

        // ------------------------------------------------------------------ the street front
        static void DpFront(Transform root, Transform b, Transform arrive, out Transform outside)
        {
            var front = new GameObject("Street front").transform; front.SetParent(root);
            var FB = Matrix4x4.TRS(b.position, b.rotation, Vector3.one);
            var fwd = b.forward; fwd.y = 0; fwd.Normalize();
            Vector3 W(float x, float y, float z) => FB.MultiplyPoint3x4(new Vector3(x, y, z));
            Vector3 WU(float u, float y, float z) => W(-u, y, z);
            float G(float x, float z) { var p = W(x, 0, z); return SidneyCozyTownGround(p.x, p.z) - b.position.y; }
            Quaternion R(float yaw) => FB.rotation * Quaternion.Euler(0, yaw, 0);
            float RC = DpRecess;

            // ---- night lights: the sign, the canopy, the lanterns by the door
            var signLight = CLight(front, "Sign light", W(0, DpGround + 1.6f, 2.4f), new Color(1f, 0.84f, 0.6f), 6f, 0);
            signLight.enabled = false; signLight.gameObject.AddComponent<SidneyLamp>().lightSource = signLight;
            var canopy = CLight(front, "Canopy light", W(0, 3.6f, 0.4f), new Color(1f, 0.82f, 0.56f), 6.0f, 0);
            canopy.enabled = false; canopy.gameObject.AddComponent<SidneyLamp>().lightSource = canopy;
            var lan = new MB(); var lanGlow = new MB();
            foreach (var s in new[] { -1f, 1f })
            {
                float lu = s * 2.875f;
                lan.Box(PU(lu, 2.45f, 0.2f), new Vector3(0.08f, 0.08f, 0.16f), H("#3A2B22"));
                lan.Box(PU(lu, 2.3f, 0.32f), new Vector3(0.26f, 0.05f, 0.26f), H("#3A2B22")); lan.Box(PU(lu, 2.75f, 0.32f), new Vector3(0.3f, 0.06f, 0.3f), H("#3A2B22"));
                lanGlow.Box(PU(lu, 2.52f, 0.32f), new Vector3(0.2f, 0.4f, 0.2f), Color.white);
                var ll = CLight(front, "Lantern light", WU(lu, 2.5f, 0.6f), new Color(1f, 0.78f, 0.5f), 4.0f, 0);
                ll.enabled = false; ll.gameObject.AddComponent<SidneyLamp>().lightSource = ll;
            }
            Emit(lan, "Lanterns", front, FB); Emit(lanGlow, "Lantern glass", front, FB, bkGlow, false);

            // ---- the six display windows (WIN-2): glass over a shallow lit display of the section's goods.  Never a room.
            var disp = new MB(); var bulbs = new MB();
            for (int k = 0; k < DpBays.Length; k++)
            {
                var o = DpBays[k]; float u0 = o[0] + 0.12f, u1 = o[1] - 0.12f, cu = (u0 + u1) / 2, ww = u1 - u0, y0 = 0.75f, y1 = 3.43f, zb = -1.15f, zg = -0.15f;
                var col = DpSectionColor(DpBaySection[k]);
                Color back = Color.Lerp(H("#F6DFC6"), col, 0.12f);
                disp.Box(PU(cu, (y0 + y1) / 2, zb), new Vector3(ww, y1 - y0, 0.04f), back);
                disp.Box(PU(cu, y0 - 0.02f, (zb + zg) / 2), new Vector3(ww, 0.04f, zg - zb), H("#C98A4B"));
                disp.Box(PU(cu, y1 + 0.01f, (zb + zg) / 2), new Vector3(ww, 0.02f, zg - zb), H("#FBF1E2"));
                foreach (var eu in new[] { u0 + 0.01f, u1 - 0.01f }) disp.Box(PU(eu, (y0 + y1) / 2, (zb + zg) / 2), new Vector3(0.02f, y1 - y0, zg - zb), back * 0.95f);
                // a little cloud badge of the section on the back panel
                disp.Cyl(PU(cu, y1 - 0.55f, zb + 0.03f), 0.32f, 0.03f, col, 18, Quaternion.Euler(90, 0, 0));
                disp.Cyl(PU(cu - 0.25f, y1 - 0.62f, zb + 0.03f), 0.24f, 0.03f, col, 16, Quaternion.Euler(90, 0, 0));
                disp.Cyl(PU(cu + 0.25f, y1 - 0.62f, zb + 0.03f), 0.24f, 0.03f, col, 16, Quaternion.Euler(90, 0, 0));
                // a plinth or two for the goods
                disp.Box(PU(cu + 0.75f, y0 + 0.2f, zb + 0.45f), new Vector3(0.75f, 0.4f, 0.6f), H("#E9C08A"));
                bulbs.Cyl(PU(cu, y1 - 0.03f, zb + 0.5f), 0.14f, 0.03f, Color.white, 12);
                CLight(front, "Display light", WU(cu, y1 - 0.4f, zb + 0.6f), new Color(1f, 0.86f, 0.62f), 3.2f, 1.3f);
                var gc = Card(front, "Display glass", WU(cu, (y0 + y1) / 2, zg), fwd, Vector3.up, ww, y1 - y0, bkGlassMat);
                gc.shadowCastingMode = ShadowCastingMode.Off;
                float fy = y0, pz = zb + 0.5f;
                GameObject M(string id, float du, float y, float dz, float yaw, float sc = 1f) => DpModel(id, front, WU(cu + du, y, dz), R(yaw), sc * 1.3f, false);
                switch (k)
                {
                    case 0: M("dept_pot_daisies", -1.15f, fy, pz, 0); M("dept_watering_can", -0.45f, fy, pz + 0.1f, -20); M("dept_pot_pink", 0.2f, fy, pz - 0.1f, 0); M("dept_pot_stack", 0.75f, fy + 0.4f, pz - 0.05f, 0); M("dept_gloves", 0.95f, fy + 0.4f, pz + 0.2f, 15); M("dept_hydrangea", 1.25f, fy, pz + 0.25f, 0); break;
                    case 1: M("dept_shelf_cleaning", -0.6f, fy, zb + 0.18f, 0, 0.62f); M("dept_mop", 0.25f, fy, pz, 10); M("dept_basket", 0.75f, fy + 0.4f, pz, 0); M("dept_soap_brush", 1.3f, fy, pz + 0.2f, 30); break;
                    case 2: M("dept_baguettes", -1.05f, fy, pz, 0); M("dept_bananas", 0.75f, fy + 0.4f, pz, 0); M("dept_grapes", -0.3f, fy, pz + 0.15f, 0); M("dept_cookies", 0.25f, fy, pz + 0.2f, 0); M("dept_kale", 1.3f, fy, pz + 0.1f, 0); break;
                    case 3: M("dept_stand_mixer", -1.1f, fy, pz, 15); M("dept_toaster", -0.45f, fy, pz + 0.15f, 0); M("dept_coffee_maker", 0.75f, fy + 0.4f, pz, 0); M("dept_kettle", 0.1f, fy, pz + 0.1f, -15); M("dept_air_fryer", 1.3f, fy, pz + 0.2f, 0); break;
                    case 4: M("dept_armchair", -0.55f, fy, pz, 15); M("dept_side_table_round", 0.6f, fy + 0.4f, pz, 0, 0.7f); M("dept_table_lamp", 0.6f, fy + 0.4f + 0.42f, pz, 0, 0.8f); M("dept_trailing_plant", -1.3f, fy, pz + 0.1f, 0, 0.9f); break;
                    case 5: M("dept_pouf", -0.6f, fy, pz + 0.1f, 0); M("dept_floor_lamp", -1.25f, fy, pz - 0.1f, 0, 0.95f); M("dept_vase_hydrangea", 0.75f, fy + 0.4f, pz, 0); M("dept_books", 0.1f, fy + 0.45f, pz + 0.05f, 10); break;
                }
            }
            Emit(disp, "Display windows", front, FB);
            Emit(bulbs, "Display lamps", front, FB, bkGlow, false);

            // ---- on the pavement: two potted trees by the entrance, two benches before the windows, the doormat
            foreach (var s in new[] { -1f, 1f }) DpModel("dept_tree_pot", front, WU(s * 3.75f, G(-s * 3.75f, 0.55f), 0.55f), R(0), 0.95f, true, 0.5f);
            foreach (var bu in new[] { -9.1f, 9.1f })
            {
                float bz = 0.62f, bx = -bu; var bm = new MB(); float gy = G(bx, bz);
                var P = Matrix4x4.TRS(new Vector3(bx, gy, bz), Quaternion.identity, Vector3.one);
                for (int k = 0; k < 4; k++) BoxM(bm, P, new Vector3(0, 0.45f, -0.18f + k * 0.12f), new Vector3(1.6f, 0.035f, 0.1f), H("#D9A15F"));
                for (int k = 0; k < 3; k++) BoxM(bm, P, new Vector3(0, 0.62f + k * 0.12f, -0.27f - k * 0.02f), new Vector3(1.6f, 0.09f, 0.03f), H("#D9A15F"));
                foreach (var ex in new[] { -1f, 1f })
                {
                    BoxM(bm, P, new Vector3(ex * 0.75f, 0.22f, 0f), new Vector3(0.05f, 0.44f, 0.5f), H("#2F3238"));
                    BoxM(bm, P, new Vector3(ex * 0.75f, 0.6f, -0.27f), new Vector3(0.05f, 0.8f, 0.05f), H("#2F3238"));
                    BoxM(bm, P, new Vector3(ex * 0.75f, 0.58f, 0f), new Vector3(0.05f, 0.04f, 0.5f), H("#2F3238"));
                }
                var bgo = Emit(bm, "Bench", front, FB);
                if (bgo) { var bc = bgo.AddComponent<BoxCollider>(); bc.size = new Vector3(1.7f, 0.8f, 0.55f); bc.center = bgo.transform.InverseTransformPoint(W(bx, gy + 0.4f, bz - 0.1f)); }
                foreach (var dx in new[] { -0.4f, 0.4f })
                    Seat(front, front.InverseTransformPoint(W(bx + dx, gy, bz)), FB.rotation.eulerAngles.y - front.eulerAngles.y, "Bench", 0.45f);
            }
            Card(front, "Doormat", W(0, 0.075f, -RC + 0.7f), Vector3.up, -fwd, 1.8f, 0.8f, cafeMat).shadowCastingMode = ShadowCastingMode.Off;

            // ---- the door, the badge
            var door = b.TransformPoint(new Vector3(0, 0, -RC)); door.y = SidneyCozyTownGround(door.x, door.z);
            outside = Spot(front, "Outside " + DpRootName, b.TransformPoint(new Vector3(0, 0, 0)) + fwd * 1.9f + Vector3.up * 0.05f, Quaternion.LookRotation(fwd).eulerAngles.y);
            outside.position = new Vector3(outside.position.x, SidneyCozyTownGround(outside.position.x, outside.position.z) + 0.05f, outside.position.z);
            Door(front, door + fwd * (RC + 0.5f) + Vector3.up * 1.0f, DpRootName, "Go inside", arrive, true, 2.6f);
            Marker(front, b.TransformPoint(new Vector3(0, 4.75f, 0)) + fwd * 2.3f, SidStore.Kind.Shop);
            DpLog.Add("street front: 6 display windows (gardening, cleaning, grocery, appliances, furniture, bedroom), 2 potted trees, 2 benches (4 seats), doormat, lanterns, door and badge");
        }
    }
}
