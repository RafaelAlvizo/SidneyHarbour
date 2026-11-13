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
    /// <summary>The Stitchery's building and street front (see SidneyStitchery.cs).  The building's own space: origin at the middle of
    /// the front wall on the ground, +z out of the front (towards Beacon Avenue), the body at z -17.4 .. 0, x -4.05 .. 4.05.  Plans
    /// are drawn in <c>u</c>, the viewer's right as you face the front (x = -u).  A cottage: a steep slate gable roof, the gable
    /// wall in cream shingles with the maroon sign and a little window, a covered porch RECESSED 1.5 m into the footprint (so
    /// no step or rail stands on the pavement) with white posts, brackets and railings; behind it a sage-and-cream wall with a
    /// maroon double door between two display windows, each under a striped maroon and cream awning.</summary>
    public static partial class SidneyPolish
    {
        const float StPorch = 1.5f, StWallT = 0.5f, StRise = 3.5f;
        // openings of the front wall (u0, u1, bottom, top)
        static readonly float[] StWinL = { -3.55f, -1.95f, 0.95f, 2.55f };
        static readonly float[] StWinR = { 1.95f, 3.55f, 0.95f, 2.55f };
        static readonly float[] StDoor = { -0.85f, 0.85f, 0.18f, 2.55f };

        static Transform StBuilding(Matrix4x4 F)
        {
            var town = SidneyTownBuilder.Root;
            var cozy = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Cozy buildings");
            if (!cozy) { cozy = new GameObject("Cozy buildings").transform; cozy.SetParent(town); }
            foreach (var old in cozy.Cast<Transform>().Where(t => t.name == StKit).ToList()) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(StKit);
            go.transform.SetParent(cozy, false);
            go.transform.SetPositionAndRotation(F.GetColumn(3), F.rotation); go.transform.localScale = Vector3.one;
            var B = Matrix4x4.TRS(go.transform.position, go.transform.rotation, Vector3.one);
            StExterior(go.transform, B);
            // collision: the body (the porch is open at the front, so the box starts behind the posts), and the roof so nobody walks onto it
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, StE / 2, -(StD + StPorch) / 2); col.size = new Vector3(StW - 0.1f, StE, StD - StPorch);
            var roof = go.AddComponent<BoxCollider>(); roof.center = new Vector3(0, StE + 1.3f, -StD / 2 - 0.1f); roof.size = new Vector3(StW - 0.6f, 2.6f, StD - 0.4f);
            var porch = go.AddComponent<BoxCollider>(); porch.center = new Vector3(0, 0.6f, -StPorch / 2); porch.size = new Vector3(StW - 0.1f, 1.2f, StPorch);          // the deck and railings
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
            StLog.Add("venue building " + StKit + " at " + go.transform.position.ToString("F2"));
            return go.transform;
        }

        /// <summary>A flat-fronted triangle of stepped strips (the gable wall), base width <paramref name="w"/> at y0, apex at y0 + rise.</summary>
        static void StTriangle(MB mb, float y0, float w, float rise, float z0, float z1, Color col, int n = 16)
        {
            float h = rise / n;
            for (int i = 0; i < n; i++)
            {
                float ym = (i + 0.5f) * h, wid = w * (1f - ym / rise);
                mb.Box(new Vector3(0, y0 + ym, (z0 + z1) / 2), new Vector3(wid + 0.04f, h * 1.03f, z1 - z0), col);
            }
        }

        static void StExterior(Transform b, Matrix4x4 B)
        {
            float E = StE, hx = StW / 2, D = StD, PD = StPorch, WT = StWallT;
            var I = Matrix4x4.identity;
            var wm = new MB(); var rm = new MB(); var dm = new MB(); var gm = new MB(); var sm = new MB(); var am = new MB();
            void RU(MB mb, float u0, float u1, float y0, float y1, float z0, float z1, Color c) => LR(mb, -u1, -u0, y0, y1, z0, z1, c);
            float zW = -PD - WT;                                                     // the back of the front wall

            // ---- the body: plinth, the sage siding behind the porch, the side walls (full depth), the front wall with its openings
            LR(wm, -hx - 0.03f, hx + 0.03f, 0f, 0.3f, -D, 0.02f, H("#CFC4A6"));
            LR(wm, -hx, hx, 0.3f, E, -D, zW, StSage);
            foreach (var s in new[] { -1f, 1f })
            {
                float a = s > 0 ? hx - 0.15f : -hx, c = s > 0 ? hx : -hx + 0.15f;
                LR(wm, a, c, 0.3f, E, zW, 0f, StSage);                                   // the porch's side walls
                for (int k = 0; k < 14; k++) LR(wm, s > 0 ? hx : -hx - 0.012f, s > 0 ? hx + 0.012f : -hx, 0.4f + k * 0.2f, 0.4f + k * 0.2f + 0.025f, -D, 0f, StSageDk);    // siding courses on the outside
            }
            // the front wall (cream over a sage dado), in pieces around the openings
            var openings = new[] { StWinL, StDoor, StWinR };
            float prev = -hx + 0.15f, wallTop = 3.25f;
            foreach (var o in openings)
            {
                if (o[0] > prev + 0.001f) { RU(wm, prev, o[0], 0.3f, wallTop, zW, -PD, StCream); RU(wm, prev, o[0], 0.3f, 0.95f, -PD, -PD + 0.04f, StSage); }
                prev = o[1];
                if (o[2] > 0.3f) RU(wm, o[0], o[1], 0.3f, o[2], zW, -PD, StSage);                          // under the window
                RU(wm, o[0], o[1], o[3], wallTop, zW, -PD, StCream);                                         // over the opening
            }
            if (hx - 0.15f > prev + 0.001f) { RU(wm, prev, hx - 0.15f, 0.3f, wallTop, zW, -PD, StCream); RU(wm, prev, hx - 0.15f, 0.3f, 0.95f, -PD, -PD + 0.04f, StSage); }

            // ---- the porch: deck, step, ceiling, white posts with brackets, railings with balusters, the header beam
            RU(dm, -hx + 0.15f, hx - 0.15f, 0.0f, 0.2f, -PD, -0.45f, StWood);                                // the deck
            RU(dm, -1.5f, 1.5f, 0.0f, 0.1f, -0.45f, -0.02f, StWoodLt);                                       // the step (inside the footprint)
            RU(wm, -hx + 0.15f, hx - 0.15f, 3.25f, 3.3f, -PD, 0f, StCream * 0.96f);                          // the ceiling of the porch
            foreach (var s in new[] { -1f, 1f })
            {
                foreach (var pu in new[] { s * 3.72f, s * 1.62f })
                {
                    RU(wm, pu - 0.1f, pu + 0.1f, 0.2f, 3.3f, -0.3f, -0.1f, StTrim);                          // the post
                    RU(wm, pu - 0.14f, pu + 0.14f, 0.2f, 0.45f, -0.34f, -0.06f, StTrim * 0.97f);             // its base
                    RU(wm, pu - 0.14f, pu + 0.14f, 3.1f, 3.3f, -0.34f, -0.06f, StTrim * 0.97f);              // its cap
                }
                // brackets: little stepped quarter-circles either side of each post under the header
                foreach (var pu in new[] { s * 3.72f, s * 1.62f })
                    foreach (var side in new[] { -1f, 1f })
                        for (int k = 0; k < 4; k++)
                            RU(wm, pu + side * (0.1f + k * 0.09f) - 0.045f, pu + side * (0.1f + k * 0.09f) + 0.045f, 3.1f - (3 - k) * 0.075f - 0.07f, 3.1f - (3 - k) * 0.075f, -0.3f, -0.1f, StTrim);
                // the railing between the outer post and the door post
                float r0 = Mathf.Min(s * 1.72f, s * 3.62f), r1 = Mathf.Max(s * 1.72f, s * 3.62f);
                RU(wm, r0, r1, 0.2f, 0.45f, -0.26f, -0.14f, StSage);                                           // the sage base panel
                RU(wm, r0, r1, 0.45f, 0.5f, -0.28f, -0.12f, StTrim); RU(wm, r0, r1, 0.98f, 1.06f, -0.3f, -0.1f, StTrim);
                int nb = 9; for (int k = 0; k < nb; k++) { float bu = r0 + (k + 0.5f) * (r1 - r0) / nb; RU(wm, bu - 0.018f, bu + 0.018f, 0.5f, 0.98f, -0.22f, -0.18f, StTrim); }
            }
            RU(wm, -hx, hx, 3.25f, 3.72f, -0.4f, 0.12f, StTrim);                                              // the header beam (a little proud of the front line)
            RU(wm, -hx, hx, 3.18f, 3.25f, -0.34f, 0.08f, StTrim * 0.95f);

            // ---- the gable: cream shingles in stepped courses, white barge boards, the little window, the roof
            StTriangle(wm, 3.72f, 2 * hx, StRise - 0.12f, -0.3f, -0.02f, StShingle);
            for (int k = 0; k < 14; k++)                                                                      // shingle courses
            {
                float y = 3.9f + k * 0.22f, wid = 2 * hx * (1f - (y - E) / StRise) - 0.1f; if (wid < 0.15f) break;
                wm.Box(new Vector3(0, y, -0.015f), new Vector3(wid, 0.018f, 0.03f), StShingle * 0.9f);
            }
            StTriangle(wm, E, 2 * hx, StRise - 0.05f, -D, -D + 0.3f, StShingle);                                // the back gable
            LR(sm, -0.5f, 0.5f, 5.0f, 5.9f, -D - 0.03f, -D + 0.03f, StTrim); LR(sm, -0.42f, 0.42f, 5.08f, 5.82f, -D - 0.04f, -D, H("#7FA3C8"));
            float a2 = hx + 0.45f, r0y = E - 0.45f * StRise / hx, apex = E + StRise;
            // the roof: two slabs from the eaves (overhanging 0.45 m) to the ridge, the ridge cap, standing-seam battens
            float ang = Mathf.Atan2(apex - r0y, a2) * Mathf.Rad2Deg, len = Mathf.Sqrt(a2 * a2 + (apex - r0y) * (apex - r0y)) + 0.12f, zc = (0.5f + (-D - 0.5f)) / 2, zl = D + 1.0f;
            foreach (var s in new[] { -1f, 1f })
            {
                var q = Quaternion.Euler(0, 0, -s * ang); var mid = new Vector3(s * a2 / 2, (r0y + apex) / 2 + 0.07f, zc);
                rm.Box(mid, new Vector3(len, 0.15f, zl), s > 0 ? StRoof : StRoof * 0.94f, q);
                for (int k = 1; k < 9; k++)                                                                  // battens up the slope
                {
                    float t = k / 9f; var p = new Vector3(s * a2 * (1 - t), r0y + (apex - r0y) * t + 0.17f, zc);
                    rm.Box(p, new Vector3(0.05f, 0.04f, zl - 0.2f), StRoofLt, q);
                }
                // the barge board (a white board along the front gable edge, and one at the back)
                foreach (var zz in new[] { 0.5f, -D - 0.5f })
                    rm.Box(new Vector3(s * a2 / 2, (r0y + apex) / 2 + 0.07f - 0.1f, zz), new Vector3(len + 0.06f, 0.3f, 0.09f), StTrim, q);
            }
            rm.Box(new Vector3(0, apex + 0.17f, zc), new Vector3(0.3f, 0.12f, zl), StRoofLt);
            rm.Box(new Vector3(0, apex + 0.05f, zc), new Vector3(0.7f, 0.12f, zl), StRoof * 0.9f);
            // the front-gable's eave return under the barge boards and a king-post trim
            LR(wm, -0.04f, 0.04f, 3.72f, 4.0f, -0.1f, 0.14f, StTrim);
            // the little 4-pane window in the gable's peak, white frame
            {
                float wu = 0.46f, y0 = 5.6f, y1 = 6.5f;
                LR(sm, -wu, wu, y0, y1, -0.05f, 0.03f, StTrim); LR(sm, -wu + 0.06f, wu - 0.06f, y0 + 0.06f, y1 - 0.06f, 0.03f, 0.045f, H("#7FA3C8"));
                LR(sm, -0.02f, 0.02f, y0, y1, 0.03f, 0.08f, StTrim); LR(sm, -wu, wu, (y0 + y1) / 2 - 0.02f, (y0 + y1) / 2 + 0.02f, 0.03f, 0.08f, StTrim);
                LR(sm, -wu - 0.07f, wu + 0.07f, y0 - 0.06f, y0, -0.05f, 0.14f, StTrim);
            }

            // ---- display windows in the recessed front wall: white frames, muntins, the shallow lit display behind (see StFront)
            foreach (var o in new[] { StWinL, StWinR })
            {
                float u0 = o[0], u1 = o[1], yb = o[2], yt = o[3], mid = (u0 + u1) / 2;
                RU(dm, u0 - 0.07f, u0, yb - 0.07f, yt + 0.07f, zW + 0.12f, -PD + 0.05f, StTrim); RU(dm, u1, u1 + 0.07f, yb - 0.07f, yt + 0.07f, zW + 0.12f, -PD + 0.05f, StTrim);
                RU(dm, u0 - 0.07f, u1 + 0.07f, yt, yt + 0.09f, zW + 0.12f, -PD + 0.06f, StTrim); RU(dm, u0 - 0.1f, u1 + 0.1f, yb - 0.1f, yb, zW + 0.12f, -PD + 0.14f, StTrim);      // sill
                RU(dm, mid - 0.025f, mid + 0.025f, yb, yt, -PD - 0.1f, -PD, StTrim);                          // the centre muntin
                RU(dm, u0, u1, (yb + yt) / 2 + 0.2f - 0.025f, (yb + yt) / 2 + 0.2f + 0.025f, -PD - 0.1f, -PD, StTrim);   // the transom bar
            }
            // ---- the striped awnings over the windows (maroon and cream), under the porch roof: bottom edge 2.7 m
            foreach (var o in new[] { StWinL, StWinR })
            {
                float cu = (o[0] + o[1]) / 2, wd = o[1] - o[0] + 0.3f; int n = 8; float sw = wd / n;
                float top = 3.1f, bot = 2.75f, zf = 0.85f, alen = Mathf.Sqrt(zf * zf + (top - bot) * (top - bot)), aang = Mathf.Atan2(top - bot, zf) * Mathf.Rad2Deg;
                for (int i = 0; i < n; i++)
                {
                    float u = cu - wd / 2 + (i + 0.5f) * sw; var col = i % 2 == 0 ? StMaroonLt : StCream;
                    am.Box(PU(u, (top + bot) / 2 + 0.02f, -PD + zf / 2 - 0.02f), new Vector3(sw, 0.04f, alen), col, Quaternion.Euler(aang, 0, 0));
                    RU(am, u - sw * 0.46f, u + sw * 0.46f, bot - 0.18f, bot + 0.02f, -PD + zf - 0.03f, -PD + zf + 0.01f, col);         // the scalloped valance
                    am.Box(PU(u, bot - 0.2f, -PD + zf - 0.01f), new Vector3(sw * 0.5f, 0.05f, 0.04f), col * 0.95f);
                }
                foreach (var s in new[] { -1f, 1f }) am.Box(PU(cu + s * wd / 2, (top + bot) / 2 - 0.1f, -PD + zf / 2 - 0.02f), new Vector3(0.03f, 0.34f, alen), StMaroonDk, Quaternion.Euler(aang, 0, 0));
            }

            // ---- the door: a maroon double door with six panes a leaf, white frame, brass pulls, a gold-wood threshold
            {
                float dh = StDoor[1], dt = StDoor[3];
                RU(dm, -dh - 0.1f, -dh, 0.1f, dt + 0.1f, zW + 0.1f, -PD + 0.04f, StTrim); RU(dm, dh, dh + 0.1f, 0.1f, dt + 0.1f, zW + 0.1f, -PD + 0.04f, StTrim);
                RU(dm, -dh - 0.1f, dh + 0.1f, dt, dt + 0.12f, zW + 0.1f, -PD + 0.06f, StTrim);
                foreach (var s in new[] { -1f, 1f })
                {
                    float u0 = s > 0 ? 0.015f : -dh, u1 = s > 0 ? dh : -0.015f, mid = (u0 + u1) / 2;
                    RU(dm, u0, u1, 0.18f, dt, -PD - 0.2f, -PD - 0.13f, StMaroon);
                    RU(dm, u0 + 0.12f, u1 - 0.12f, 0.95f, 2.3f, -PD - 0.13f, -PD - 0.115f, H("#F2D79A"));          // the lit panes
                    RU(dm, u0 + 0.1f, u1 - 0.1f, 0.4f, 0.85f, -PD - 0.13f, -PD - 0.1f, StMaroonDk);               // the kick panel
                    RU(dm, mid - 0.018f, mid + 0.018f, 0.95f, 2.3f, -PD - 0.14f, -PD - 0.09f, StMaroonDk);
                    for (int k = 1; k < 3; k++) { float y = 0.95f + k * (2.3f - 0.95f) / 3f; RU(dm, u0 + 0.12f, u1 - 0.12f, y - 0.018f, y + 0.018f, -PD - 0.14f, -PD - 0.09f, StMaroonDk); }
                    float hp = s > 0 ? 0.1f : -0.1f; RU(dm, hp - 0.02f, hp + 0.02f, 0.9f, 1.55f, -PD - 0.11f, -PD - 0.03f, StBrass);   // the long brass pulls
                }
                RU(dm, -dh, dh, 0.1f, 0.18f, zW + 0.1f, -PD + 0.04f, StWoodLt);
            }
            // ---- wall lanterns either side of the door
            foreach (var s in new[] { -1f, 1f })
            {
                float lu = s * 1.28f;
                RU(dm, lu - 0.04f, lu + 0.04f, 2.0f, 2.45f, -PD + 0.0f, -PD + 0.1f, H("#3A2B22"));
                RU(dm, lu - 0.1f, lu + 0.1f, 2.4f, 2.46f, -PD + 0.02f, -PD + 0.3f, H("#3A2B22"));
                RU(dm, lu - 0.09f, lu + 0.09f, 1.95f, 2.0f, -PD + 0.1f, -PD + 0.3f, H("#3A2B22"));
                RU(gm, lu - 0.07f, lu + 0.07f, 2.02f, 2.38f, -PD + 0.12f, -PD + 0.28f, Color.white);
            }
            // ---- the porch lamp under the ceiling
            gm.Cyl(PU(0, 3.0f, -PD + 0.7f), 0.14f, 0.12f, Color.white, 12, null, 0.09f);

            // ---- the side wall's windows (the roundabout side, local -x): four-pane windows in white frames
            foreach (var zc2 in new[] { -4.0f, -9.0f, -14.0f })
            {
                float wy0 = 1.0f, wy1 = 2.5f, hw2 = 0.55f; var M = Matrix4x4.TRS(new Vector3(-hx, 0, zc2), Quaternion.Euler(0, -90, 0), Vector3.one);
                BoxM(sm, M, new Vector3(0, (wy0 + wy1) / 2, 0.012f), new Vector3(hw2 * 2, wy1 - wy0, 0.02f), H("#8DB6C6"));
                foreach (var sd in new[] { -1f, 1f }) BoxM(sm, M, new Vector3(sd * hw2, (wy0 + wy1) / 2, 0.05f), new Vector3(0.08f, wy1 - wy0 + 0.08f, 0.1f), StTrim);
                foreach (var y in new[] { wy0 - 0.04f, wy1 + 0.04f }) BoxM(sm, M, new Vector3(0, y, 0.05f), new Vector3(hw2 * 2 + 0.16f, 0.08f, 0.1f), StTrim);
                BoxM(sm, M, new Vector3(0, (wy0 + wy1) / 2, 0.06f), new Vector3(0.04f, wy1 - wy0, 0.06f), StTrim); BoxM(sm, M, new Vector3(0, (wy0 + wy1) / 2, 0.06f), new Vector3(hw2 * 2, 0.04f, 0.06f), StTrim);
                BoxM(sm, M, new Vector3(0, wy0 - 0.17f, 0.12f), new Vector3(hw2 * 2 - 0.1f, 0.16f, 0.16f), StSageDk);   // a flower box
            }
            Emit(wm, "Stitchery walls", b, B); Emit(rm, "Stitchery roof", b, B); Emit(dm, "Stitchery door and porch", b, B); Emit(sm, "Stitchery windows", b, B); Emit(am, "Stitchery awnings", b, B);
            Emit(gm, "Stitchery lantern glass", b, B, glow, false);

            // ---- the sign: a maroon plaque with a cream rim, a little embroidery-hoop emblem on top, laurel sprigs, "The Stitchery"
            var sb = new MB();
            float sy0 = 4.02f, sy1 = 5.18f, sw2 = 1.78f;
            LR(sb, -sw2 - 0.08f, sw2 + 0.08f, sy0 - 0.08f, sy1 + 0.08f, -0.02f, 0.12f, StCream); LDisc(sb, 0, sy1 + 0.08f, sw2 + 0.08f, 0.38f, -0.02f, 0.12f, StCream, 8);
            LR(sb, -sw2, sw2, sy0, sy1, 0.12f, 0.16f, StMaroon); LDisc(sb, 0, sy1, sw2, 0.3f, 0.12f, 0.16f, StMaroon, 8);
            LR(sb, -sw2 + 0.1f, sw2 - 0.1f, sy0 + 0.1f, sy1 - 0.02f, 0.16f, 0.168f, StMaroonDk * 1.1f);
            // the hoop emblem: a wooden ring with a cream disc, a pink flower, a needle with a thread
            {
                var hc = new Vector3(0, sy1 + 0.32f, 0.17f);
                for (int k = 0; k < 16; k++) { float aa = k * Mathf.PI * 2 / 16; sb.Box(hc + new Vector3(Mathf.Cos(aa) * 0.3f, Mathf.Sin(aa) * 0.3f, 0), new Vector3(0.13f, 0.07f, 0.06f), StWoodLt, Quaternion.Euler(0, 0, aa * Mathf.Rad2Deg + 90)); }
                sb.Cyl(hc + new Vector3(0, 0, -0.02f), 0.27f, 0.05f, StCream, 16, Quaternion.Euler(90, 0, 0));
                for (int k = 0; k < 5; k++) { float aa = k * Mathf.PI * 2 / 5; sb.Sphere(hc + new Vector3(Mathf.Cos(aa) * 0.07f, Mathf.Sin(aa) * 0.07f, 0.04f), 0.055f, H("#EE8AA8"), 6); }
                sb.Sphere(hc + new Vector3(0, 0, 0.05f), 0.04f, H("#F4C542"), 6);
                sb.Box(hc + new Vector3(0.34f, 0.12f, 0.03f), new Vector3(0.5f, 0.018f, 0.018f), H("#B9BCC4"), Quaternion.Euler(0, 0, 38));
            }
            foreach (var s in new[] { -1f, 1f })
                for (int k = 0; k < 4; k++) sb.Box(new Vector3(s * (1.42f + k * 0.07f), 4.28f + k * 0.14f, 0.18f), new Vector3(0.26f, 0.06f, 0.02f), H("#8FB07A"), Quaternion.Euler(0, 0, s * (34 - k * 9)));
            var sign = Emit(sb, "Stitchery sign board", b, B);
            if (signFont && sign)
            {
                var tg = new GameObject("Text The Stitchery"); tg.transform.SetParent(sign.transform, false);
                tg.transform.localPosition = new Vector3(0, 4.62f, 0.178f); tg.transform.localRotation = Quaternion.Euler(0, 180, 0);
                var tm = tg.AddComponent<TextMesh>(); tm.text = "The Stitchery"; tm.font = signFont; tm.fontSize = 96; tm.characterSize = 0.48f / 9.6f;
                tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = StCream;
                var mr = tg.GetComponent<MeshRenderer>(); mr.sharedMaterial = signFont.material; mr.shadowCastingMode = ShadowCastingMode.Off;
                tg.AddComponent<SidSignText>();
            }
            StLog.Add("exterior: sage and cream walls, slate gable roof, recessed porch with posts, brackets and railings, maroon double door, 2 striped awnings, gable sign with hoop emblem, little gable window, side windows");
        }
        static Vector3 PU(float u, float y, float z) => new Vector3(-u, y, z);

        // ------------------------------------------------------------------ the street front
        static void StFront(Transform root, Transform b, Transform arrive, out Transform outside)
        {
            var front = new GameObject("Street front").transform; front.SetParent(root);
            var FB = Matrix4x4.TRS(b.position, b.rotation, Vector3.one);
            var fwd = b.forward; fwd.y = 0; fwd.Normalize();
            Vector3 W(float x, float y, float z) => FB.MultiplyPoint3x4(new Vector3(x, y, z));
            float G(float x, float z) { var p = W(x, 0, z); return SidneyCozyTownGround(p.x, p.z) - b.position.y; }
            Quaternion R(float yaw) => FB.rotation * Quaternion.Euler(0, yaw, 0);
            float PD = StPorch, zW = -PD - StWallT;
            var signLight = CLight(front, "Sign light", W(0, 6.0f, 1.6f), new Color(1f, 0.84f, 0.6f), 4.4f, 0);
            signLight.enabled = false; signLight.gameObject.AddComponent<SidneyLamp>().lightSource = signLight;
            var canopy = CLight(front, "Porch light", W(0, 2.8f, -PD + 0.7f), new Color(1f, 0.8f, 0.55f), 4.5f, 0);
            canopy.enabled = false; canopy.gameObject.AddComponent<SidneyLamp>().lightSource = canopy;
            foreach (var s in new[] { -1f, 1f })
            {
                var ll = CLight(front, "Lantern light", W(-s * 1.28f, 2.2f, -PD + 0.4f), new Color(1f, 0.78f, 0.5f), 4.0f, 0);
                ll.enabled = false; ll.gameObject.AddComponent<SidneyLamp>().lightSource = ll;
            }

            // ---- the display windows (WIN-2): glass over a shallow lit display: left a mannequin with a scarf, yarn and folded fabric;
            //      right shelves of thread spools, a hoop and fabric rolls.  Never a room.
            var disp = new MB(); var bulbs = new MB();
            int bi = 0;
            foreach (var o in new[] { StWinL, StWinR })
            {
                float xa = -o[1], xb = -o[0], cx = (xa + xb) / 2, ww = xb - xa, y0 = o[2], y1 = o[3], zb = zW;
                Color back = H("#F0D7B8"), floor = H("#B9793C");
                disp.Box(new Vector3(cx, (y0 + y1) / 2, zb + 0.02f), new Vector3(ww, y1 - y0, 0.03f), back);
                disp.Box(new Vector3(cx, y0 + 0.01f, (zb - PD) / 2), new Vector3(ww, 0.02f, -(zb + PD)), floor);
                disp.Box(new Vector3(cx, y1 - 0.01f, (zb - PD) / 2), new Vector3(ww, 0.02f, -(zb + PD)), H("#F8EEDB"));
                foreach (var ex in new[] { xa + 0.01f, xb - 0.01f }) disp.Box(new Vector3(ex, (y0 + y1) / 2, (zb - PD) / 2), new Vector3(0.02f, y1 - y0, -(zb + PD)), back * 0.95f);
                float zc2 = zb + 0.22f;
                if (bi == 0)
                {
                    // the mannequin: a pole on a round base, a cream torso with a pink scarf, a yarn basket and folded fabrics beside it
                    var mc = new Vector3(cx - 0.35f, y0 + 0.02f, zc2);
                    disp.Cyl(mc, 0.17f, 0.03f, H("#5A4636"), 12); disp.Cyl(mc + Vector3.up * 0.03f, 0.018f, 0.7f, H("#5A4636"), 8);
                    disp.Cyl(mc + Vector3.up * 0.72f, 0.14f, 0.48f, H("#F2E3CF"), 12, null, 0.11f); disp.Sphere(mc + Vector3.up * 1.26f, 0.07f, H("#F2E3CF"), 8);
                    disp.Box(mc + new Vector3(0, 1.08f, 0.0f), new Vector3(0.3f, 0.07f, 0.26f), H("#F08CB5")); disp.Box(mc + new Vector3(0.12f, 0.9f, 0.1f), new Vector3(0.07f, 0.3f, 0.04f), H("#F08CB5"));
                    var bc = new Vector3(cx + 0.38f, y0 + 0.02f, zc2 + 0.05f);
                    disp.Cyl(bc, 0.2f, 0.26f, H("#B98A4E"), 12, null, 0.25f);
                    foreach (var (dx, dy, col) in new[] { (-0.07f, 0.0f, "#C9AEDD"), (0.08f, 0.02f, "#F2A3A3"), (0.0f, 0.1f, "#F4D589"), (-0.02f, -0.03f, "#A9CBA0") }) disp.Sphere(bc + new Vector3(dx, 0.3f + dy, 0), 0.1f, H(col), 8);
                    for (int k = 0; k < 4; k++) disp.Box(new Vector3(cx + 0.38f, y0 + 0.05f + k * 0.05f, zc2 - 0.25f), new Vector3(0.4f - k * 0.01f, 0.04f, 0.26f), H(LSpines[(k * 3 + 1) % LSpines.Length]), Quaternion.Euler(0, 6 - k * 5, 0));
                    // an embroidery hoop on the back panel
                    StHoop(disp, new Vector3(cx + 0.35f, y1 - 0.45f, zb + 0.05f), Vector3.forward, 0.22f, H("#EE8AA8"));
                }
                else
                {
                    foreach (var ty in new[] { y0 + 0.5f, y0 + 1.0f }) disp.Box(new Vector3(cx - 0.2f, ty, zc2 - 0.08f), new Vector3(ww - 0.55f, 0.035f, 0.28f), StWoodLt);
                    for (int r = 0; r < 2; r++)
                        for (int k = 0; k < 9; k++) { float sx = cx - 0.2f - (ww - 0.55f) / 2 + 0.1f + k * 0.14f; disp.Cyl(new Vector3(sx, y0 + 0.535f + r * 0.5f, zc2 - 0.08f), 0.045f, 0.1f, H(StRainbow[(k * 2 + r * 5) % StRainbow.Length]), 8); }
                    StHoop(disp, new Vector3(cx - 0.45f, y0 + 0.28f, zc2 - 0.0f), Vector3.forward, 0.2f, H("#C9AEDD"));
                    // fabric rolls standing at the right
                    for (int k = 0; k < 3; k++) disp.Cyl(new Vector3(cx + 0.55f + k * 0.12f, y0 + 0.02f, zc2 - 0.05f), 0.07f, 0.9f - k * 0.08f, H(new[] { "#F2A3A3", "#9DB6DB", "#F4D589" }[k]), 8);
                }
                bulbs.Cyl(new Vector3(cx, y1 - 0.2f, zc2), 0.12f, 0.08f, Color.white, 10, null, 0.07f);
                CLight(front, "Display light", W(cx, y1 - 0.3f, zc2), new Color(1f, 0.8f, 0.52f), 2.8f, 1.5f);
                var gc = Card(front, "Display glass", W(cx, (y0 + y1) / 2, -PD - 0.02f), fwd, Vector3.up, ww, y1 - y0, bkGlassMat);
                gc.shadowCastingMode = ShadowCastingMode.Off;
                bi++;
            }
            Emit(disp, "Display windows", front, FB);
            Emit(bulbs, "Display lamps", front, FB, bkGlow, false);

            // ---- flower boxes under the windows, topiary pots by the door, a bench with a plaid cushion, the chalkboard, the mat
            var fb = new MB();
            foreach (var o in new[] { StWinL, StWinR })
            {
                float cu = -(o[0] + o[1]) / 2, ww = o[1] - o[0];
                fb.Box(new Vector3(cu, o[2] - 0.17f, -PD + 0.16f), new Vector3(ww + 0.1f, 0.2f, 0.26f), StSageDk);
                fb.Box(new Vector3(cu, o[2] - 0.17f, -PD + 0.3f), new Vector3(ww + 0.12f, 0.04f, 0.04f), StTrim);
                for (int k = 0; k < 6; k++) fb.Sphere(new Vector3(cu + (k - 2.5f) * 0.27f, o[2] - 0.03f, -PD + 0.16f + ((k % 2) * 2 - 1) * 0.03f), 0.12f, H(k % 3 == 2 ? "#C9AEDD" : "#F08CB5"), 7);
                for (int k = 0; k < 5; k++) fb.Sphere(new Vector3(cu + (k - 2f) * 0.3f, o[2] - 0.09f, -PD + 0.32f), 0.07f, H("#6FA55C"), 6);
            }
            foreach (var s in new[] { -1f, 1f })
            {
                var pc = new Vector3(s * 1.2f, 0.2f, -PD + 0.7f);
                fb.Cyl(pc, 0.23f, 0.42f, H("#DCC7A1"), 14, null, 0.26f); fb.Cyl(pc + Vector3.up * 0.4f, 0.27f, 0.05f, H("#C9B48C"), 14);
                fb.Cyl(pc + Vector3.up * 0.44f, 0.27f, 0.85f, H("#5E8F4E"), 12, null, 0.06f);
                for (int k = 0; k < 9; k++) { float aa = k * 2.4f; fb.Sphere(pc + new Vector3(Mathf.Cos(aa) * 0.2f, 0.62f + k * 0.07f, Mathf.Sin(aa) * 0.2f), 0.045f, H("#FFF1D6"), 5); }
            }
            Emit(fb, "Flower boxes and topiary", front, FB);
            {
                float bu = -3.0f, bz = 0.95f, bx = -bu; var bm = new MB(); float gy = G(bx, bz);
                var P = Matrix4x4.TRS(new Vector3(bx, gy, bz), Quaternion.identity, Vector3.one);
                for (int k = 0; k < 4; k++) BoxM(bm, P, new Vector3(0, 0.45f, -0.18f + k * 0.12f), new Vector3(1.5f, 0.035f, 0.1f), H("#E8A857"));
                for (int k = 0; k < 3; k++) BoxM(bm, P, new Vector3(0, 0.62f + k * 0.12f, -0.27f - k * 0.02f), new Vector3(1.5f, 0.09f, 0.03f), H("#E8A857"));
                foreach (var ex in new[] { -1f, 1f })
                {
                    BoxM(bm, P, new Vector3(ex * 0.7f, 0.22f, 0f), new Vector3(0.05f, 0.44f, 0.5f), H("#2F3238"));
                    BoxM(bm, P, new Vector3(ex * 0.7f, 0.6f, -0.27f), new Vector3(0.05f, 0.8f, 0.05f), H("#2F3238"));
                    BoxM(bm, P, new Vector3(ex * 0.7f, 0.58f, 0f), new Vector3(0.05f, 0.04f, 0.5f), H("#2F3238"));
                }
                BoxM(bm, P, new Vector3(-0.35f, 0.56f, -0.05f), new Vector3(0.42f, 0.14f, 0.34f), H("#B8C4DD"));       // a plaid cushion
                BoxM(bm, P, new Vector3(-0.35f, 0.565f, -0.05f), new Vector3(0.43f, 0.01f, 0.35f), H("#8FA0C8"));
                var bgo = Emit(bm, "Bench", front, FB);
                if (bgo) { var bc = bgo.AddComponent<BoxCollider>(); bc.size = new Vector3(1.6f, 0.8f, 0.55f); bc.center = bgo.transform.InverseTransformPoint(W(bx, gy + 0.4f, bz - 0.1f)); }
                foreach (var dx in new[] { -0.4f, 0.4f })
                    Seat(front, front.InverseTransformPoint(W(bx + dx, gy, bz)), (FB.rotation).eulerAngles.y - front.eulerAngles.y, "Bench", 0.45f);
            }
            {
                float ax = -3.1f, az = 1.0f; var am2 = new MB(); float gy = G(ax, az);
                var P = Matrix4x4.TRS(new Vector3(ax, gy, az), Quaternion.Euler(0, -12, 0), Vector3.one);
                var tilt = Quaternion.Euler(-12, 0, 0);
                am2.Box(P.MultiplyPoint3x4(new Vector3(0, 0.5f, 0.12f)), new Vector3(0.66f, 0.98f, 0.045f), StWood, P.rotation * tilt);
                am2.Box(P.MultiplyPoint3x4(tilt * new Vector3(0, 0, 0.03f) + new Vector3(0, 0.5f, 0.12f)), new Vector3(0.56f, 0.86f, 0.02f), H("#2F2A26"), P.rotation * tilt);
                am2.Box(P.MultiplyPoint3x4(new Vector3(0, 0.5f, -0.12f)), new Vector3(0.66f, 0.98f, 0.045f), StWood, P.rotation * Quaternion.Euler(12, 0, 0));
                // a spool of thread and a needle drawn in chalk
                am2.Cyl(P.MultiplyPoint3x4(tilt * new Vector3(0, 0.05f, 0.045f) + new Vector3(0, 0.5f, 0.12f)), 0.1f, 0.012f, H("#F08CB5"), 10, P.rotation * tilt * Quaternion.Euler(90, 0, 0));
                am2.Box(P.MultiplyPoint3x4(tilt * new Vector3(0.1f, 0.12f, 0.05f) + new Vector3(0, 0.5f, 0.12f)), new Vector3(0.3f, 0.012f, 0.01f), H("#F4EBD8"), P.rotation * tilt * Quaternion.Euler(0, 0, 40));
                var ago = Emit(am2, "Chalkboard A-frame", front, FB);
                if (ago) { var bc = ago.AddComponent<BoxCollider>(); bc.size = new Vector3(0.7f, 1.0f, 0.5f); bc.center = ago.transform.InverseTransformPoint(W(ax, gy + 0.5f, az)); }
            }
            Card(front, "Doormat", W(0, 0.22f, -PD + 0.7f), Vector3.up, -fwd, 1.5f, 0.7f, cafeMat).shadowCastingMode = ShadowCastingMode.Off;

            // ---- the door, the badge
            var door = b.TransformPoint(new Vector3(0, 0, -PD - 0.2f)); door.y = SidneyCozyTownGround(door.x, door.z);
            outside = Spot(front, "Outside " + StRootName, b.TransformPoint(new Vector3(0, 0, 0)) + fwd * 1.9f + Vector3.up * 0.05f, Quaternion.LookRotation(fwd).eulerAngles.y);
            outside.position = new Vector3(outside.position.x, SidneyCozyTownGround(outside.position.x, outside.position.z) + 0.05f, outside.position.z);
            Door(front, door + fwd * (PD + 0.7f) + Vector3.up * 1.0f, StRootName, "Go inside", arrive, true, 2.4f);
            Marker(front, b.TransformPoint(new Vector3(0, 3.2f, 0)) + fwd * 2.2f, SidStore.Kind.Shop);
            StLog.Add("street front: sign, display windows 2 (mannequin; thread shelves), flower boxes, topiary pots, bench (2 seats), chalkboard, doormat, door and badge");
        }

        /// <summary>An embroidery hoop: a wooden ring, a cream fabric disc and a little pink flower, facing <paramref name="n"/>.</summary>
        static void StHoop(MB mb, Vector3 c, Vector3 n, float r, Color flower)
        {
            var q = Quaternion.LookRotation(n);
            int seg = 14;
            for (int k = 0; k < seg; k++)
            {
                float a = k * Mathf.PI * 2 / seg;
                mb.Box(c + q * new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0.0f), new Vector3(r * 0.5f, r * 0.2f, r * 0.2f), StWoodLt, q * Quaternion.Euler(0, 0, a * Mathf.Rad2Deg + 90));
            }
            mb.Cyl(c + q * new Vector3(0, 0, -0.012f), r * 0.93f, 0.025f, StCream, 16, q * Quaternion.Euler(90, 0, 0));
            for (int k = 0; k < 5; k++) { float a = k * Mathf.PI * 2 / 5; mb.Sphere(c + q * new Vector3(Mathf.Cos(a) * r * 0.28f, Mathf.Sin(a) * r * 0.28f, 0.03f), r * 0.2f, flower, 6); }
            mb.Sphere(c + q * new Vector3(0, 0, 0.04f), r * 0.14f, H("#F4C542"), 6);
            mb.Box(c + q * new Vector3(0, -r * 0.62f, 0.03f), new Vector3(r * 0.9f, r * 0.05f, r * 0.04f), H("#6FA55C"), q * Quaternion.Euler(0, 0, 8));
        }
    }
}
