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
    /// <summary>The Sidney Library's building and street front (see SidneyLibrary.cs).  The building's own space: origin at the
    /// middle of the front wall on the ground, +z out of the front (towards Beacon Avenue), the body at z -17.6 .. 0,
    /// x -5.1 .. 5.1.  It is 10.2 m wide because that is the lot east of Morning Tide (flush with its east wall, clear of
    /// the pavement of the cross street at x -95).  Each side of the door: a wing with an arched display window under a
    /// shallow barrel roof; in the middle the portico with the arched door and striped awning, under the arched pediment
    /// with the sign board and the open-book finial.</summary>
    public static partial class SidneyPolish
    {
        static System.Random libRng;
        // the arched display bays either side of the door (x ranges), the opening's heights
        const float LBayX0 = 2.15f, LBayX1 = 4.55f, LBayY0 = 0.62f, LBaySpring = 2.4f, LBayRise = 0.7f, LBayDepth = 0.6f;
        const float LDoorHalf = 0.85f, LDoorSpring = 2.35f, LDoorRise = 0.5f;

        static Transform LibBuilding(Matrix4x4 F)
        {
            var town = SidneyTownBuilder.Root;
            var cozy = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Cozy buildings");
            if (!cozy) { cozy = new GameObject("Cozy buildings").transform; cozy.SetParent(town); }
            foreach (var old in cozy.Cast<Transform>().Where(t => t.name == LibKit).ToList()) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(LibKit);
            go.transform.SetParent(cozy, false);
            go.transform.SetPositionAndRotation(F.GetColumn(3), F.rotation); go.transform.localScale = Vector3.one;
            var B = Matrix4x4.TRS(go.transform.position, go.transform.rotation, Vector3.one);
            LibExterior(go.transform, B);
            // collision: the body inside the walls, and the roof so nobody walks up onto it
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, LibEave / 2, -LibD / 2); col.size = new Vector3(LibW - 0.1f, LibEave, LibD);
            var roof = go.AddComponent<BoxCollider>(); roof.center = new Vector3(0, LibEave + 1.6f, -LibD / 2 - 0.1f); roof.size = new Vector3(LibW - 0.4f, 3.2f, LibD - 0.4f);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
            LibLog.Add("venue building " + LibKit + " at " + go.transform.position.ToString("F2"));
            return go.transform;
        }

        static void LibExterior(Transform b, Matrix4x4 B)
        {
            float E = LibEave, hx = LibW / 2, D = LibD;
            var I = Matrix4x4.identity;
            var wm = new MB(); var rm = new MB(); var dm = new MB(); var gm = new MB(); var sm = new MB();

            // ---- body, plinth and the front layer (the display bays are recessed into it)
            LR(wm, -hx, hx, 0.35f, E, -D, -LBayDepth, LWall);
            LR(wm, -hx - 0.04f, hx + 0.04f, 0f, 0.35f, -D, 0.04f, LStone);
            void Pier(float x0, float x1, float y0, float y1) { if (x1 > x0 && y1 > y0) LR(wm, x0, x1, y0, y1, -LBayDepth, 0f, LWall); }
            foreach (var s in new[] { -1f, 1f })
            {
                float a = Mathf.Min(s * LBayX0, s * LBayX1), b2 = Mathf.Max(s * LBayX0, s * LBayX1);
                Pier(s > 0 ? 4.55f : -hx, s > 0 ? hx : -4.55f, 0.35f, E);                                  // the outer pier
                Pier(a, b2, 0.35f, LBayY0);                                                              // under the window
                Pier(a, b2, LBaySpring + LBayRise, E);                                                   // over the arch
                LArchCorners(wm, I, a, b2, LBaySpring, LBayRise, -LBayDepth, 0f, LWall);
                Pier(Mathf.Min(s * LDoorHalf, s * 1.7f), Mathf.Max(s * LDoorHalf, s * 1.7f), 0.35f, E);    // beside the door
                // the pilasters either side of the portico, with caps
                float p0 = Mathf.Min(s * 1.7f, s * LBayX0), p1 = Mathf.Max(s * 1.7f, s * LBayX0);
                LR(wm, p0, p1, 0.35f, E + 0.22f, -LBayDepth, 0.2f, LTrim);
                LR(wm, p0 - 0.04f, p1 + 0.04f, E - 0.1f, E + 0.22f, -LBayDepth, 0.24f, LTrim * 0.97f);
                LR(wm, p0 - 0.03f, p1 + 0.03f, 0.35f, 0.6f, -LBayDepth, 0.24f, LStone);
                // the corner pilasters
                float c0 = s > 0 ? hx - 0.4f : -hx, c1 = s > 0 ? hx : -hx + 0.4f;
                LR(wm, c0, c1, 0.35f, E + 0.22f, -LBayDepth, 0.12f, LTrim);
            }
            // above and beside the door: the arched opening
            Pier(-LDoorHalf, LDoorHalf, LDoorSpring + LDoorRise, E);
            LArchCorners(wm, I, -LDoorHalf, LDoorHalf, LDoorSpring, LDoorRise, -LBayDepth, 0f, LWall);
            // cornice, with the arched pediment and sign board over the portico
            LR(wm, -hx - 0.1f, hx + 0.1f, E, E + 0.22f, -D - 0.1f, 0.3f, LTrim);
            LR(wm, -hx - 0.06f, hx + 0.06f, E - 0.12f, E, -D, 0.14f, LTrim * 0.95f);
            LR(wm, -1.7f, 1.7f, E + 0.22f, 5.6f, -D, -0.4f, LWall);
            LR(wm, -1.95f, 1.95f, E + 0.22f, 5.4f, -0.4f, 0.12f, LGreen); LDisc(wm, 0, 5.4f, 1.95f, 1.95f, -0.4f, 0.12f, LGreen, 14);
            LR(wm, -1.72f, 1.72f, E + 0.22f, 5.4f, -0.4f, 0.15f, LCream); LDisc(wm, 0, 5.4f, 1.72f, 1.72f, -0.4f, 0.15f, LCream, 14);
            // the vault faces under the wing roofs, front and back
            const float R = 2.0f; float yEnd = E + 0.22f, a0 = Mathf.Asin(1.7f / R), rise = R * (1f - Mathf.Cos(a0)), yc = yEnd + rise - R;
            foreach (var s in new[] { -1f, 1f })
            {
                float cx = s * 3.5f;
                for (int i = 0; i < 6; i++)
                {
                    float y0 = yEnd + i * rise / 6f, y1 = yEnd + (i + 1) * rise / 6f, ym = (y0 + y1) / 2, cs = Mathf.Clamp01((ym - yc) / R), hw2 = R * Mathf.Sqrt(1 - cs * cs);
                    LR(wm, cx - hw2, cx + hw2, y0, y1 + 0.01f, -0.3f, 0f, LWall);
                    LR(wm, cx - hw2, cx + hw2, y0, y1 + 0.01f, -D, -D + 0.3f, LWall);
                }
                // the barrel roof: eight tilted strips, standing-seam ribs between them
                float zMid = (0.3f + (-D - 0.1f)) / 2, zLen = D + 0.4f;
                for (int k = 0; k < 8; k++)
                {
                    float t0 = -a0 + 2 * a0 * k / 8f, t1 = -a0 + 2 * a0 * (k + 1) / 8f;
                    var p0 = new Vector2(cx + R * Mathf.Sin(t0), yc + R * Mathf.Cos(t0)); var p1 = new Vector2(cx + R * Mathf.Sin(t1), yc + R * Mathf.Cos(t1));
                    var mid = (p0 + p1) / 2; var d = p1 - p0; float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
                    rm.Box(new Vector3(mid.x, mid.y, zMid), new Vector3(d.magnitude + 0.06f, 0.16f, zLen), LRoof, Quaternion.Euler(0, 0, ang));
                    if (k > 0) rm.Box(new Vector3(cx + (R + 0.05f) * Mathf.Sin(t0), yc + (R + 0.05f) * Mathf.Cos(t0), zMid), new Vector3(0.07f, 0.1f, zLen), LRib, Quaternion.Euler(0, 0, -t0 * Mathf.Rad2Deg));
                }
            }
            // the central block's flat roof, the chimney
            LR(rm, -1.75f, 1.75f, 5.6f, 5.7f, -D, -0.35f, LRoof);
            LR(wm, -3.95f, -3.15f, E + 0.3f, 6.9f, -9.0f, -8.2f, LBrick); LR(wm, -4.02f, -3.08f, 6.9f, 7.02f, -9.07f, -8.13f, LStone);

            // ---- the door: set back in its portico, two green leaves with glass, an arched transom, brass pulls, a gold threshold
            LR(dm, -LDoorHalf - 0.08f, -LDoorHalf, 0.07f, LDoorSpring, -LBayDepth, 0.02f, LGreenDk); LR(dm, LDoorHalf, LDoorHalf + 0.08f, 0.07f, LDoorSpring, -LBayDepth, 0.02f, LGreenDk);
            LArc(dm, I, 0, LDoorSpring, LDoorHalf + 0.04f, LDoorRise + 0.04f, 0.09f, -LBayDepth, 0.02f, LGreenDk);
            foreach (var s in new[] { -1f, 1f })
            {
                float x0 = s > 0 ? 0.02f : -LDoorHalf, x1 = s > 0 ? LDoorHalf : -0.02f;
                LR(dm, x0, x1, 0.07f, LDoorSpring, -0.52f, -0.45f, LGreen);
                LR(dm, x0 + 0.14f, x1 - 0.14f, 0.95f, 2.15f, -0.45f, -0.43f, H("#BFD9DC"));
                LR(dm, x0 + 0.1f, x1 - 0.1f, 0.62f, 0.9f, -0.45f, -0.42f, LGreenDk);
                float hxp = s > 0 ? 0.1f : -0.1f;
                LR(dm, hxp - 0.015f, hxp + 0.015f, 0.95f, 1.45f, -0.43f, -0.37f, LBrass);
            }
            int ntr = 6; float htr = LDoorRise / ntr;
            for (int i = 0; i < ntr; i++) { float ym = (i + 0.5f) * htr, hh = (LDoorHalf - 0.02f) * Mathf.Sqrt(Mathf.Max(0.0001f, 1f - (ym / LDoorRise) * (ym / LDoorRise))); LR(dm, -hh, hh, LDoorSpring + i * htr, LDoorSpring + (i + 1) * htr * 1.02f, -0.5f, -0.45f, H("#BFD9DC")); }
            LR(dm, -0.03f, 0.03f, 0.07f, LDoorSpring + LDoorRise, -0.5f, -0.4f, LGreenDk);
            LR(dm, -1.0f, 1.0f, 0f, 0.07f, -LBayDepth, 0.18f, LGold);

            // ---- the striped awning over the door (its lowest edge is 2.65 m above the pavement)
            {
                float top = 3.45f, bot = 2.85f, zf = 1.0f, len = Mathf.Sqrt(zf * zf + (top - bot) * (top - bot)), ang = Mathf.Atan2(top - bot, zf) * Mathf.Rad2Deg;
                int n = 8; float sw = 3.1f / n;
                for (int i = 0; i < n; i++)
                {
                    float x = -1.55f + (i + 0.5f) * sw; var col = i % 2 == 0 ? H("#7FA07C") : LCream;
                    dm.Box(new Vector3(x, (top + bot) / 2 + 0.02f, zf / 2 - 0.01f), new Vector3(sw, 0.04f, len), col, Quaternion.Euler(ang, 0, 0));
                    LR(dm, x - sw * 0.46f, x + sw * 0.46f, bot - 0.19f, bot + 0.02f, zf - 0.03f, zf + 0.01f, col);
                }
                foreach (var s in new[] { -1f, 1f }) { dm.Box(new Vector3(s * 1.54f, (top + bot) / 2 - 0.1f, zf / 2 - 0.01f), new Vector3(0.03f, 0.34f, len), LGreenDk, Quaternion.Euler(ang, 0, 0)); }
            }

            // ---- wall lanterns either side of the door, on the pilasters
            foreach (var s in new[] { -1f, 1f })
            {
                float lx = s * 1.93f;
                LR(dm, lx - 0.04f, lx + 0.04f, 2.05f, 2.45f, 0.2f, 0.27f, H("#4B3626"));
                LR(dm, lx - 0.1f, lx + 0.1f, 2.4f, 2.46f, 0.2f, 0.44f, H("#4B3626"));
                LR(dm, lx - 0.09f, lx + 0.09f, 2.0f, 2.05f, 0.27f, 0.45f, H("#4B3626"));
                LR(gm, lx - 0.07f, lx + 0.07f, 2.07f, 2.38f, 0.3f, 0.42f, Color.white);
            }

            // ---- the side (east) wall and the back: arched windows drawn on the wall, glass in a green frame
            var glassCol = H("#8DB6C6");
            foreach (var zc in new[] { -4.0f, -8.5f })
                LWindowDecal(sm, Matrix4x4.TRS(new Vector3(hx, 0, zc), Quaternion.Euler(0, 90, 0), Vector3.one), 0.75f, 0.9f, 2.7f, 0.5f, LGreenDk, LWall, glassCol);
            var rear = Matrix4x4.TRS(new Vector3(0, 0, -D), Quaternion.Euler(0, 180, 0), Vector3.one);
            LWindowDecal(sm, rear, 1.3f, 0.9f, 2.8f, 1.0f, LGreenDk, LWall, glassCol);
            foreach (var x in new[] { -3.9f, 3.9f }) LWindowDecal(sm, Matrix4x4.TRS(new Vector3(x, 0, -D), Quaternion.Euler(0, 180, 0), Vector3.one), 0.8f, 3.05f, 3.65f, 0f, LGreenDk, LWall, glassCol);
            // the open book on the pediment
            {
                LR(sm, -0.6f, 0.6f, 7.3f, 7.42f, -0.25f, 0.12f, LTrim);
                var pg = H("#FFF6E0"); var cov = H("#B9873A");
                foreach (var s in new[] { -1f, 1f })
                {
                    sm.Box(new Vector3(s * 0.3f, 7.62f, -0.07f), new Vector3(0.62f, 0.5f, 0.05f), cov, Quaternion.Euler(0, 0, -s * 9));
                    sm.Box(new Vector3(s * 0.29f, 7.66f, -0.035f), new Vector3(0.56f, 0.44f, 0.04f), pg, Quaternion.Euler(0, 0, -s * 9));
                    for (int k = 0; k < 4; k++) sm.Box(new Vector3(s * 0.3f, 7.52f + k * 0.085f, -0.01f), new Vector3(0.38f, 0.012f, 0.02f), H("#CDB89A"), Quaternion.Euler(0, 0, -s * 9));
                }
                sm.Box(new Vector3(0, 7.58f, -0.06f), new Vector3(0.06f, 0.5f, 0.06f), cov);
            }
            Emit(wm, "Library walls", b, B); Emit(rm, "Library roof", b, B); Emit(dm, "Library door and awning", b, B); Emit(sm, "Library windows and finial", b, B);
            Emit(gm, "Library lantern glass", b, B, glow, false);

            // ---- the sign board: a gold rim, a green face, "Sidney" over "Library" (lit softly after dark)
            var sb = new MB();
            LR(sb, -1.52f, 1.52f, 4.88f, 6.22f, 0.13f, 0.18f, LGold);
            LR(sb, -1.42f, 1.42f, 4.98f, 6.12f, 0.18f, 0.21f, LGreen);
            LR(sb, -1.34f, 1.34f, 5.06f, 6.04f, 0.21f, 0.215f, LGreenDk);
            foreach (var s in new[] { -1f, 1f }) { sb.Box(new Vector3(s * 1.22f, 5.55f, 0.225f), new Vector3(0.1f, 0.1f, 0.03f), LGold, Quaternion.Euler(0, 0, 45)); LR(sb, s * 1.22f - 0.12f, s * 1.22f + 0.12f, 5.545f, 5.555f, 0.215f, 0.23f, LGold); }
            LR(sb, -0.62f, 0.62f, 5.2f - 0.02f, 5.2f, 0.215f, 0.23f, LGold);
            var sign = Emit(sb, "Library sign board", b, B);
            if (signFont && sign)
            {
                void Line(string text, float y, float h, Color ink)
                {
                    var tg = new GameObject("Text " + text); tg.transform.SetParent(sign.transform, false);
                    tg.transform.localPosition = new Vector3(0, y, 0.235f); tg.transform.localRotation = Quaternion.Euler(0, 180, 0);
                    var tm = tg.AddComponent<TextMesh>(); tm.text = text; tm.font = signFont; tm.fontSize = 96; tm.characterSize = h / 9.6f;
                    tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = ink;
                    var mr = tg.GetComponent<MeshRenderer>(); mr.sharedMaterial = signFont.material; mr.shadowCastingMode = ShadowCastingMode.Off;
                    tg.AddComponent<SidSignText>();
                }
                Line("Sidney", 5.78f, 0.34f, H("#FBEBD1"));
                Line("Library", 5.36f, 0.5f, H("#FFF3D6"));
            }
            LibLog.Add("exterior: walls, barrel roofs, portico and door, awning, sign board, finial, " + (2 + 1 + 2) + " side/back windows");
        }

        // ------------------------------------------------------------------ the street front
        static void LibFront(Transform root, Transform b, Transform arrive, out Transform outside)
        {
            var front = new GameObject("Street front").transform; front.SetParent(root);
            var FB = Matrix4x4.TRS(b.position, b.rotation, Vector3.one);
            var fwd = b.forward; fwd.y = 0; fwd.Normalize();
            Vector3 W(float x, float y, float z) => FB.MultiplyPoint3x4(new Vector3(x, y, z));
            float G(float x, float z) { var p = W(x, 0, z); return SidneyCozyTownGround(p.x, p.z) - b.position.y; }
            Quaternion R(float yaw) => FB.rotation * Quaternion.Euler(0, yaw, 0);
            var signLight = CLight(front, "Sign light", W(0, 6.3f, 1.6f), new Color(1f, 0.84f, 0.6f), 4.2f, 0);
            signLight.enabled = false; signLight.gameObject.AddComponent<SidneyLamp>().lightSource = signLight;
            var canopy = CLight(front, "Canopy light", W(0, 2.7f, 0.7f), new Color(1f, 0.8f, 0.55f), 4.5f, 0);
            canopy.enabled = false; canopy.gameObject.AddComponent<SidneyLamp>().lightSource = canopy;
            foreach (var s in new[] { -1f, 1f })
            {
                var ll = CLight(front, "Lantern light", W(s * 1.93f, 2.2f, 0.55f), new Color(1f, 0.78f, 0.5f), 4.2f, 0);
                ll.enabled = false; ll.gameObject.AddComponent<SidneyLamp>().lightSource = ll;
            }

            // ---- the display windows (WIN-2): glass over a shallow lit bookshelf display, never a room
            var disp = new MB(); var bulbs = new MB();
            int bi = 0;
            foreach (var s in new[] { -1f, 1f })
            {
                float a = Mathf.Min(s * LBayX0, s * LBayX1), b2 = Mathf.Max(s * LBayX0, s * LBayX1), cx = (a + b2) / 2, ww = b2 - a, y0 = LBayY0, y1 = LBaySpring + LBayRise, zb = -LBayDepth;
                Color back = H("#B9773E"), floor = H("#8A5A2E");
                disp.Box(new Vector3(cx, (y0 + y1) / 2, zb + 0.02f), new Vector3(ww, y1 - y0, 0.03f), back);
                disp.Box(new Vector3(cx, y0 + 0.01f, zb / 2), new Vector3(ww, 0.02f, -zb), floor);
                disp.Box(new Vector3(cx, y1 - 0.01f, zb / 2), new Vector3(ww, 0.02f, -zb), H("#EADBC0"));
                foreach (var ex in new[] { a + 0.01f, b2 - 0.01f }) disp.Box(new Vector3(ex, (y0 + y1) / 2, zb / 2), new Vector3(0.02f, y1 - y0, -zb), back * 0.95f);
                // a bookcase with a lamp, a plant and a pile of books on the floor
                float side = bi == 0 ? 1f : -1f;
                LBookcase(disp, Matrix4x4.TRS(new Vector3(cx + side * 0.32f, y0 + 0.02f, zb + 0.2f), Quaternion.identity, Vector3.one), 1.5f, 1.5f, 0.3f, 4, false);
                float lx = cx - side * 0.85f;
                disp.Cyl(new Vector3(lx, y0 + 0.02f, -0.28f), 0.1f, 0.03f, LBrass, 10);
                disp.Cyl(new Vector3(lx, y0 + 0.05f, -0.28f), 0.012f, 1.0f, LBrass, 8);
                bulbs.Cyl(new Vector3(lx, y0 + 1.05f, -0.28f), 0.17f, 0.22f, Color.white, 12, null, 0.11f);
                for (int k = 0; k < 4; k++) disp.Box(new Vector3(cx - side * 0.15f + (k % 2) * 0.03f, y0 + 0.05f + k * 0.045f, -0.18f), new Vector3(0.3f - k * 0.015f, 0.04f, 0.22f), H(LSpines[(k * 3 + bi) % LSpines.Length]), Quaternion.Euler(0, k * 17, 0));
                CModel("cafe_plant_small", front, W(cx - side * 0.5f, y0 + 0.02f, -0.3f), R(bi * 90), 0.9f, false);
                CLight(front, "Display light", W(cx, y1 - 0.4f, -0.25f), new Color(1f, 0.8f, 0.52f), 2.8f, 1.5f);
                // the glass
                var gc = Card(front, "Display glass", W(cx, (y0 + y1) / 2, -0.3f), fwd, Vector3.up, ww, y1 - y0, libGlassMat);
                gc.shadowCastingMode = ShadowCastingMode.Off;
                // the window's frame, sill and arch ring on the face of the wall
                bi++;
            }
            Emit(disp, "Display windows", front, FB);
            Emit(bulbs, "Display lamps", front, FB, libGlow, false);
            var fr = new MB();
            foreach (var s in new[] { -1f, 1f })
            {
                float a = Mathf.Min(s * LBayX0, s * LBayX1), b2 = Mathf.Max(s * LBayX0, s * LBayX1), cx = (a + b2) / 2, hw = (b2 - a) / 2;
                var M = Matrix4x4.TRS(new Vector3(cx, 0, 0), Quaternion.identity, Vector3.one);
                foreach (var ex in new[] { -1f, 1f }) BoxM(fr, M, new Vector3(ex * hw, (LBayY0 + LBaySpring) / 2, 0.02f), new Vector3(0.1f, LBaySpring - LBayY0, 0.12f), LGreen);
                BoxM(fr, M, new Vector3(0, LBayY0 - 0.04f, 0.08f), new Vector3(hw * 2 + 0.24f, 0.08f, 0.24f), LTrim);
                LArc(fr, M, 0, LBaySpring, hw, LBayRise, 0.1f, -0.04f, 0.08f, LGreen);
                BoxM(fr, M, new Vector3(0, (LBayY0 + LBaySpring + LBayRise) / 2, 0.0f), new Vector3(0.06f, LBaySpring + LBayRise - LBayY0, 0.06f), LGreen);
                BoxM(fr, M, new Vector3(0, LBayY0 + (LBaySpring - LBayY0) * 0.6f, 0.0f), new Vector3(hw * 2, 0.05f, 0.06f), LGreen);
                // keystone and a brass sill rail
                BoxM(fr, M, new Vector3(0, LBaySpring + LBayRise + 0.04f, 0.06f), new Vector3(0.2f, 0.16f, 0.1f), LTrim);
            }
            Emit(fr, "Display window frames", front, FB);

            // ---- on the pavement: hydrangea planters by the door, a bench, the chalkboard A-frame, the mat
            foreach (var ex in new[] { -1f, 1f })
            {
                float px = ex * 2.4f, pz = 0.8f;
                var pl = CModel("cafe_planter", front, W(px, G(px, pz), pz), R(0), 0.8f, true, 0.9f);
                if (pl) pl.name = "Planter";
                CModel("cafe_hydrangea", front, W(px, G(px, pz) + FurnF("cafe_planter", "rim", 0.56f) * 0.8f - 0.3f, pz), R(ex * 30), 3.0f, false);
            }
            // the bench (on the east side, in front of the wing's window): green iron ends, wood slats, facing the street
            {
                float bx = 3.75f, bz = 0.75f; var bm = new MB(); float gy = G(bx, bz);
                var P = Matrix4x4.TRS(new Vector3(bx, gy, bz), Quaternion.identity, Vector3.one);
                for (int k = 0; k < 4; k++) BoxM(bm, P, new Vector3(0, 0.45f, -0.18f + k * 0.12f), new Vector3(1.5f, 0.035f, 0.1f), H("#E8A857"));
                for (int k = 0; k < 3; k++) BoxM(bm, P, new Vector3(0, 0.62f + k * 0.12f, -0.27f - k * 0.02f), new Vector3(1.5f, 0.09f, 0.03f), H("#E8A857"));
                foreach (var ex in new[] { -1f, 1f })
                {
                    BoxM(bm, P, new Vector3(ex * 0.7f, 0.22f, 0f), new Vector3(0.05f, 0.44f, 0.5f), LGreenDk);
                    BoxM(bm, P, new Vector3(ex * 0.7f, 0.6f, -0.27f), new Vector3(0.05f, 0.8f, 0.05f), LGreenDk);
                    BoxM(bm, P, new Vector3(ex * 0.7f, 0.58f, 0f), new Vector3(0.05f, 0.04f, 0.5f), LGreenDk);
                }
                var bgo = Emit(bm, "Bench", front, FB);
                if (bgo) { var bc = bgo.AddComponent<BoxCollider>(); bc.center = new Vector3(bx, gy + 0.4f, bz - 0.1f); bc.size = new Vector3(1.6f, 0.8f, 0.55f); bc.center = bgo.transform.InverseTransformPoint(W(bx, gy + 0.4f, bz - 0.1f)); }
                foreach (var dx in new[] { -0.4f, 0.4f })
                    Seat(front, front.InverseTransformPoint(W(bx + dx, gy, bz)), (FB.rotation).eulerAngles.y - front.eulerAngles.y, "Bench", 0.45f);
            }
            {
                float ax = -4.0f, az = 1.0f; var am = new MB(); float gy = G(ax, az);
                var P = Matrix4x4.TRS(new Vector3(ax, gy, az), Quaternion.Euler(0, 14, 0), Vector3.one);
                var board = H("#2F2A26"); var wood = LWood;
                var tilt = Quaternion.Euler(-12, 0, 0);
                am.Box(P.MultiplyPoint3x4(new Vector3(0, 0.5f, 0.12f)), new Vector3(0.66f, 0.98f, 0.045f), wood, P.rotation * tilt);
                am.Box(P.MultiplyPoint3x4(tilt * new Vector3(0, 0, 0.03f) + new Vector3(0, 0.5f, 0.12f)), new Vector3(0.56f, 0.86f, 0.02f), board, P.rotation * tilt);
                am.Box(P.MultiplyPoint3x4(new Vector3(0, 0.5f, -0.12f)), new Vector3(0.66f, 0.98f, 0.045f), wood, P.rotation * Quaternion.Euler(12, 0, 0));
                // the open book drawn in chalk
                foreach (var s in new[] { -1f, 1f })
                    am.Box(P.MultiplyPoint3x4(tilt * new Vector3(s * 0.12f, 0.1f, 0.045f) + new Vector3(0, 0.5f, 0.12f)), new Vector3(0.2f, 0.26f, 0.01f), H("#F4EBD8"), P.rotation * tilt * Quaternion.Euler(0, 0, -s * 8));
                var ago = Emit(am, "Chalkboard A-frame", front, FB);
                if (ago) { var bc = ago.AddComponent<BoxCollider>(); bc.size = new Vector3(0.7f, 1.0f, 0.5f); bc.center = ago.transform.InverseTransformPoint(W(ax, gy + 0.5f, az)); }
            }
            Card(front, "Doormat", W(0, G(0, 0.95f) + 0.012f, 0.95f), Vector3.up, -fwd, 1.5f, 0.75f, cafeMat).shadowCastingMode = ShadowCastingMode.Off;

            // ---- the door, the badge
            var door = b.TransformPoint(new Vector3(0, 0, 0.07f)); door.y = SidneyCozyTownGround(door.x, door.z);
            outside = Spot(front, "Outside " + LibRootName, door + fwd * 1.8f + Vector3.up * 0.05f, Quaternion.LookRotation(fwd).eulerAngles.y);
            Door(front, door + fwd * 0.6f + Vector3.up * 1.0f, LibRootName, "Go inside", arrive, true, 2.2f);
            Marker(front, door + Vector3.up * 2.75f + fwd * 2.4f, SidStore.Kind.Shop);
            LibLog.Add("street front: sign, display bays 2, planters 2, bench (2 seats), A-frame, doormat, door and badge");
        }
    }
}
