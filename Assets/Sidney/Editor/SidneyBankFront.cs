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
    /// <summary>The Sidney Harbour Bank's building and street front (see SidneyBank.cs).  The building's own space: origin at the
    /// middle of the front wall on the ground, +z out of the front (towards Beacon Avenue), the body at z -17.4 .. 0, x -8.5 .. 8.5.
    /// It is 17 m wide because it takes two lots (Woods &amp; Co. and the house beside it).  Plans are drawn in <c>u</c>, the
    /// viewer's right as you face the front (x = -u).  Centre: the arched pediment with the sign board and shell crest over the
    /// portico and its arched double door.  Each side: a wing with an arched display window under the hipped slate roof; on the
    /// left a blank arched niche, on the right the outdoor ATM under a navy awning.</summary>
    public static partial class SidneyPolish
    {
        const float BkBayDepth = 0.6f;
        // openings of the front layer (u0, u1, bottom, spring, rise)
        static readonly float[] BkDoor = { -1.1f, 1.1f, 0.07f, 2.6f, 0.9f };
        static readonly float[] BkWinL = { -6.1f, -3.3f, 0.8f, 2.7f, 0.85f };
        static readonly float[] BkWinR = { 3.3f, 6.1f, 0.8f, 2.7f, 0.85f };
        static readonly float[] BkAtm = { 6.7f, 8.0f, 0.07f, 2.3f, 0.4f };

        static Transform BkBuilding(Matrix4x4 F)
        {
            var town = SidneyTownBuilder.Root;
            var cozy = town.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Cozy buildings");
            if (!cozy) { cozy = new GameObject("Cozy buildings").transform; cozy.SetParent(town); }
            foreach (var old in cozy.Cast<Transform>().Where(t => t.name == BkKit).ToList()) Object.DestroyImmediate(old.gameObject);
            var go = new GameObject(BkKit);
            go.transform.SetParent(cozy, false);
            go.transform.SetPositionAndRotation(F.GetColumn(3), F.rotation); go.transform.localScale = Vector3.one;
            var B = Matrix4x4.TRS(go.transform.position, go.transform.rotation, Vector3.one);
            BkExterior(go.transform, B);
            // collision: the body inside the walls, and the roof so nobody walks up onto it
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0, BkE / 2, -BkD / 2); col.size = new Vector3(BkW - 0.1f, BkE, BkD);
            var roof = go.AddComponent<BoxCollider>(); roof.center = new Vector3(0, BkE + 1.2f, -BkD / 2 - 0.1f); roof.size = new Vector3(BkW - 0.4f, 2.4f, BkD - 0.4f);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.shadowCastingMode = ShadowCastingMode.On; r.reflectionProbeUsage = ReflectionProbeUsage.Off; }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.OccluderStatic);
            BkLog.Add("venue building " + BkKit + " at " + go.transform.position.ToString("F2"));
            return go.transform;
        }

        /// <summary>A hipped roof of tilted strips: four slopes meeting at the ridge, eaves at y0.</summary>
        static void BkHip(MB m, float x0, float x1, float z0, float z1, float y0, float rise, float th, Color col)
        {
            float cx = (x0 + x1) / 2, cz = (z0 + z1) / 2, hw = (x1 - x0) / 2, hd = (z1 - z0) / 2, s = Mathf.Min(hw, hd); int N = 9;
            float step = s / N, dy = rise / N, len = Mathf.Sqrt(step * step + dy * dy) * 1.08f, ang = Mathf.Atan2(dy, step) * Mathf.Rad2Deg;
            for (int i = 0; i < N; i++)
            {
                float t = (i + 0.5f) / N, inset = t * s, y = y0 + t * rise + th * 0.5f;
                float wX = 2 * hw - 2 * inset + 0.05f, wZ = 2 * hd - 2 * inset + 0.05f;
                m.Box(new Vector3(cx, y, z1 - inset), new Vector3(wX, th, len), col, Quaternion.Euler(ang, 0, 0));        // front
                m.Box(new Vector3(cx, y, z0 + inset), new Vector3(wX, th, len), col * 0.97f, Quaternion.Euler(-ang, 0, 0));  // back
                m.Box(new Vector3(x1 - inset, y, cz), new Vector3(len, th, wZ), col * 0.94f, Quaternion.Euler(0, 0, -ang));  // right (+x)
                m.Box(new Vector3(x0 + inset, y, cz), new Vector3(len, th, wZ), col * 0.94f, Quaternion.Euler(0, 0, ang));   // left (-x)
            }
            m.Box(new Vector3(cx, y0 + rise + th, cz), new Vector3(2 * (hw - s) + 0.5f, 0.1f, 2 * (hd - s) + 0.5f), col * 1.06f);
        }

        static void BkExterior(Transform b, Matrix4x4 B)
        {
            float E = BkE, hx = BkW / 2, D = BkD, BD = BkBayDepth;
            var I = Matrix4x4.identity;
            var wm = new MB(); var rm = new MB(); var dm = new MB(); var gm = new MB(); var sm = new MB(); var scm = new MB();
            // u-space helpers: x = -u
            void RU(MB mb, float u0, float u1, float y0, float y1, float z0, float z1, Color c) => LR(mb, -u1, -u0, y0, y1, z0, z1, c);
            Vector3 PU(float u, float y, float z) => new Vector3(-u, y, z);

            // ---- body and the plinth (open at the door)
            LR(wm, -hx, hx, 0.4f, E, -D, -BD, BkWall);
            RU(wm, -hx - 0.04f, -BkDoor[1] - 0.06f, 0f, 0.4f, -D, 0.04f, BkStone);
            RU(wm, BkDoor[1] + 0.06f, hx + 0.04f, 0f, 0.4f, -D, 0.04f, BkStone);
            RU(wm, -BkDoor[1] - 0.06f, BkDoor[1] + 0.06f, 0f, 0.4f, -D, -BD, BkStone);
            // ---- the front layer (the bays and the door are recessed into it)
            var openings = new[] { BkWinL, BkDoor, BkWinR, BkAtm };
            float prev = -hx;
            foreach (var o in openings)
            {
                if (o[0] > prev + 0.001f) RU(wm, prev, o[0], 0.4f, E, -BD, 0f, BkWall);                          // the pier before the opening
                prev = o[1];
                if (o[2] > 0.4f) RU(wm, o[0], o[1], 0.4f, o[2], -BD, 0f, BkWall);                                // under the window
                RU(wm, o[0], o[1], o[3] + o[4], E, -BD, 0f, BkWall);                                              // over the arch
                LArchCorners(wm, I, -o[1], -o[0], o[3], o[4], -BD, 0f, BkWall);
            }
            if (hx > prev + 0.001f) RU(wm, prev, hx, 0.4f, E, -BD, 0f, BkWall);
            // pilasters either side of the door and at the frontispiece edges, with caps; corner pilasters
            foreach (var s in new[] { -1f, 1f })
            {
                float a = Mathf.Min(s * 1.1f, s * 1.55f), c = Mathf.Max(s * 1.1f, s * 1.55f);
                RU(wm, a, c, 0.4f, E + 0.22f, -BD, 0.2f, BkTrim); RU(wm, a - 0.04f, c + 0.04f, E - 0.1f, E + 0.22f, -BD, 0.24f, BkTrim * 0.97f); RU(wm, a - 0.03f, c + 0.03f, 0.4f, 0.65f, -BD, 0.24f, BkStone);
                float p0 = Mathf.Min(s * 2.5f, s * 2.9f), p1 = Mathf.Max(s * 2.5f, s * 2.9f);
                RU(wm, p0, p1, 0.4f, E + 0.22f, -BD, 0.2f, BkTrim); RU(wm, p0 - 0.04f, p1 + 0.04f, 0.4f, 0.65f, -BD, 0.24f, BkStone);
                float c0 = s > 0 ? hx - 0.45f : -hx, c1 = s > 0 ? hx : -hx + 0.45f;
                RU(wm, c0, c1, 0.4f, E + 0.22f, -BD, 0.12f, BkTrim);
            }
            // cornice and frieze all round
            LR(wm, -hx - 0.1f, hx + 0.1f, E, E + 0.22f, -D - 0.1f, 0.3f, BkTrim);
            LR(wm, -hx - 0.06f, hx + 0.06f, E - 0.12f, E, -D, 0.14f, BkTrim * 0.95f);

            // ---- the frontispiece: a block over the portico under an arched pediment, the sign board and the shell crest
            RU(wm, -2.7f, 2.7f, E + 0.22f, 5.6f, -2.2f, 0.12f, BkWall);
            LR(wm, -2.95f, 2.95f, E + 0.22f, 5.6f, -2.2f, 0.2f, BkTrim); LDisc(wm, 0, 5.6f, 2.95f, 1.65f, -2.2f, 0.2f, BkTrim, 14);
            LR(wm, -2.68f, 2.68f, E + 0.22f, 5.6f, -2.2f, 0.25f, BkWall); LDisc(wm, 0, 5.6f, 2.68f, 1.48f, -2.2f, 0.25f, BkWall, 14);
            // the shell crest on the arch's crown
            {
                float cy = 6.62f; var shell = BkTrim; var rib = BkStone;
                LDisc(sm, 0, cy, 0.55f, 0.5f, 0.2f, 0.3f, shell, 8);
                for (int k = 0; k < 7; k++) { float a = (-72f + k * 24f) * Mathf.Deg2Rad; sm.Box(new Vector3(Mathf.Sin(a) * 0.3f, cy + Mathf.Cos(a) * 0.3f, 0.31f), new Vector3(0.025f, 0.48f, 0.02f), rib, Quaternion.Euler(0, 0, -a * Mathf.Rad2Deg)); }
                LR(sm, -0.2f, 0.2f, cy - 0.1f, cy, 0.2f, 0.32f, BkStone);
            }
            // the hipped slate roof over the body, ribs along the ridge lines
            float rx0 = -hx - 0.35f, rx1 = hx + 0.35f, rz0 = -D - 0.35f, rz1 = 0.3f, ry0 = E + 0.2f;
            BkHip(rm, rx0, rx1, rz0, rz1, ry0, 2.2f, 0.16f, BkRoof);
            foreach (var s in new[] { -1f, 1f }) { rm.Box(new Vector3(s * (hx + 0.35f), ry0 + 0.08f, (rz0 + rz1) / 2), new Vector3(0.12f, 0.14f, rz1 - rz0 + 0.1f), BkRoofLt); }
            rm.Box(new Vector3(0, ry0 + 0.08f, rz1), new Vector3(2 * (hx + 0.35f) + 0.1f, 0.14f, 0.12f), BkRoofLt);
            rm.Box(new Vector3(0, ry0 + 0.08f, rz0), new Vector3(2 * (hx + 0.35f) + 0.1f, 0.14f, 0.12f), BkRoofLt);
            // two small finials on the wing corners
            foreach (var s in new[] { -1f, 1f }) { sm.Cyl(new Vector3(s * (hx - 0.3f), E + 0.22f, -0.3f), 0.24f, 0.5f, BkTrim, 12); sm.Sphere(new Vector3(s * (hx - 0.3f), E + 0.9f, -0.3f), 0.22f, BkStone, 8); }

            // ---- the door: set back in its portico, two navy leaves with glazed panes, an arched transom, brass pulls and a gold threshold
            float dh = BkDoor[1], ds = BkDoor[3], dr = BkDoor[4];
            RU(dm, -dh - 0.1f, -dh, 0.07f, ds, -BD, 0.02f, BkNavyDk); RU(dm, dh, dh + 0.1f, 0.07f, ds, -BD, 0.02f, BkNavyDk);
            LArc(dm, I, 0, ds, dh + 0.05f, dr + 0.05f, 0.1f, -BD, 0.02f, BkNavyDk);
            foreach (var s in new[] { -1f, 1f })
            {
                float u0 = s > 0 ? 0.02f : -dh, u1 = s > 0 ? dh : -0.02f;
                RU(dm, u0, u1, 0.07f, ds, -0.52f, -0.45f, BkNavy);
                RU(dm, u0 + 0.12f, u1 - 0.12f, 0.9f, 2.45f, -0.45f, -0.43f, BkGlassCol);
                RU(dm, u0 + 0.1f, u1 - 0.1f, 0.5f, 0.85f, -0.45f, -0.42f, BkNavyDk);
                float mid = (u0 + u1) / 2;
                RU(dm, mid - 0.018f, mid + 0.018f, 0.9f, 2.45f, -0.45f, -0.4f, BkNavyDk);                       // muntins
                for (int k = 1; k < 3; k++) { float y = 0.9f + k * (2.45f - 0.9f) / 3f; RU(dm, u0 + 0.12f, u1 - 0.12f, y - 0.018f, y + 0.018f, -0.45f, -0.4f, BkNavyDk); }
                float hp = s > 0 ? 0.12f : -0.12f;
                RU(dm, hp - 0.02f, hp + 0.02f, 0.95f, 1.5f, -0.43f, -0.35f, BkBrass);                          // the long brass pulls
            }
            int ntr = 7; float htr = dr / ntr;
            for (int i = 0; i < ntr; i++) { float ym = (i + 0.5f) * htr, hh = (dh - 0.03f) * Mathf.Sqrt(Mathf.Max(0.0001f, 1f - (ym / dr) * (ym / dr))); RU(dm, -hh, hh, ds + i * htr, ds + (i + 1) * htr * 1.02f, -0.5f, -0.45f, BkGlassCol); }
            RU(dm, -0.03f, 0.03f, 0.07f, ds + dr, -0.5f, -0.4f, BkNavyDk);
            RU(dm, -1.25f, 1.25f, 0f, 0.07f, -BD, 0.2f, BkGold);
            // a little barrel awning over the door's step? no: the portico's own cornice shades it
            RU(dm, -1.75f, 1.75f, ds + dr + 0.15f, ds + dr + 0.27f, -BD, 0.42f, BkTrim);                       // the door's hood

            // ---- wall lanterns either side of the door
            foreach (var s in new[] { -1f, 1f })
            {
                float lu = s * 1.85f;
                RU(dm, lu - 0.04f, lu + 0.04f, 2.05f, 2.5f, 0.0f, 0.1f, H("#4B3626"));
                RU(dm, lu - 0.1f, lu + 0.1f, 2.45f, 2.52f, 0.02f, 0.3f, H("#4B3626"));
                RU(dm, lu - 0.09f, lu + 0.09f, 2.0f, 2.05f, 0.1f, 0.3f, H("#4B3626"));
                RU(gm, lu - 0.07f, lu + 0.07f, 2.07f, 2.43f, 0.12f, 0.28f, Color.white);
            }

            // ---- the ATM alcove in the right wing: a recess with a gold-rimmed arch, the machine, a navy awning
            {
                float a0 = BkAtm[0], a1 = BkAtm[1], ac = (a0 + a1) / 2, hw2 = (a1 - a0) / 2;
                RU(dm, a0, a1, 0.0f, 0.07f, -BD, 0.1f, BkStone);
                RU(dm, a0, a1, 0.07f, BkAtm[3] + BkAtm[4], -BD - 0.0f, -BD + 0.03f, BkNavyDk);                // the recess's back
                foreach (var s in new[] { -1f, 1f }) RU(dm, ac + s * hw2 - 0.05f, ac + s * hw2 + 0.05f, 0.07f, BkAtm[3], -BD, 0.1f, BkTrim);
                LArc(dm, I, -ac, BkAtm[3], hw2 + 0.02f, BkAtm[4] + 0.02f, 0.1f, -BD, 0.1f, BkTrim);
                // the ATM: a grey unit with a slanted hood, a blue screen with a little bank mark, keypad, card slot, a gold base
                float az = -0.35f, ax = -ac;
                dm.Box(new Vector3(ax, 0.2f, az), new Vector3(0.9f, 0.26f, 0.55f), BkBrass);
                dm.Box(new Vector3(ax, 0.95f, az), new Vector3(0.8f, 1.5f, 0.5f), H("#9B9488"));
                dm.Box(new Vector3(ax, 1.78f, az + 0.02f), new Vector3(0.8f, 0.25f, 0.56f), H("#A8A296"), Quaternion.Euler(-12, 0, 0));
                dm.Box(new Vector3(ax, 1.38f, az + 0.255f), new Vector3(0.52f, 0.4f, 0.03f), H("#3A3A3C"));
                scm.Box(new Vector3(ax, 1.38f, az + 0.275f), new Vector3(0.46f, 0.34f, 0.01f), Color.white);
                dm.Box(new Vector3(ax, 1.0f, az + 0.25f), new Vector3(0.5f, 0.16f, 0.04f), H("#6C675E"));
                for (int k = 0; k < 6; k++) dm.Box(new Vector3(ax - 0.12f + (k % 3) * 0.12f, 0.99f + (k / 3) * 0.07f - 0.03f, az + 0.275f), new Vector3(0.08f, 0.045f, 0.02f), k == 5 ? H("#E4C85A") : H("#D6D1C4"));
                dm.Box(new Vector3(ax, 0.72f, az + 0.255f), new Vector3(0.5f, 0.12f, 0.03f), H("#4A4742"));
                // the awning: a slanted navy slab with a scalloped valance
                float top = 3.15f, bot = 2.8f, zf = 0.8f, len = Mathf.Sqrt(zf * zf + (top - bot) * (top - bot)), ang = Mathf.Atan2(top - bot, zf) * Mathf.Rad2Deg;
                dm.Box(new Vector3(ax, (top + bot) / 2, zf / 2 - 0.02f), new Vector3(a1 - a0 + 0.5f, 0.05f, len), BkNavy, Quaternion.Euler(ang, 0, 0));
                for (int k = 0; k < 6; k++) dm.Box(new Vector3(ax - (a1 - a0 + 0.5f) / 2 + (k + 0.5f) * (a1 - a0 + 0.5f) / 6f, bot - 0.06f, zf - 0.03f), new Vector3((a1 - a0 + 0.5f) / 6f * 0.92f, 0.16f, 0.03f), BkNavy * (k % 2 == 0 ? 1f : 0.92f));
                foreach (var s in new[] { -1f, 1f }) dm.Box(new Vector3(ax + s * (a1 - a0 + 0.5f) / 2, (top + bot) / 2 - 0.1f, zf / 2 - 0.02f), new Vector3(0.03f, 0.34f, len), BkNavyDk, Quaternion.Euler(ang, 0, 0));
            }

            // ---- the blank arched niche in the left wing (a shallow recess with a trim ring)
            {
                float n0 = -7.9f, n1 = -6.7f, nc = (n0 + n1) / 2, nh = (n1 - n0) / 2, y0 = 0.7f, ys = 2.75f, ry = 0.55f;
                RU(dm, n0, n1, y0, ys, 0.0f, 0.02f, BkWall * 0.93f); LArchCorners(wm, I, -n1, -n0, ys, ry, 0.0f, 0.02f, BkWall * 0.93f);
                foreach (var s in new[] { -1f, 1f }) RU(dm, nc + s * nh - 0.05f, nc + s * nh + 0.05f, y0, ys, 0.0f, 0.09f, BkTrim);
                LArc(dm, I, -nc, ys, nh + 0.02f, ry + 0.02f, 0.1f, 0.0f, 0.09f, BkTrim);
                RU(dm, n0 - 0.05f, n1 + 0.05f, y0 - 0.08f, y0, 0.0f, 0.16f, BkTrim);
            }

            // ---- the east end (local -x: the side the cross street sees) and the back: arched windows drawn on the wall
            foreach (var zc in new[] { -3.6f, -8.7f, -13.8f })
                LWindowDecal(sm, Matrix4x4.TRS(new Vector3(-hx, 0, zc), Quaternion.Euler(0, -90, 0), Vector3.one), 0.8f, 0.9f, 2.7f, 0.5f, BkNavyDk, BkWall, BkGlassCol);
            LWindowDecal(sm, Matrix4x4.TRS(new Vector3(0, 0, -D), Quaternion.Euler(0, 180, 0), Vector3.one), 1.3f, 0.9f, 2.8f, 1.0f, BkNavyDk, BkWall, BkGlassCol);
            Emit(wm, "Bank walls", b, B); Emit(rm, "Bank roof", b, B); Emit(dm, "Bank door and awning", b, B); Emit(sm, "Bank windows and crest", b, B);
            Emit(gm, "Bank lantern glass", b, B, glow, false); Emit(scm, "Bank ATM screen", b, B, bkScreen, false);

            // ---- the sign board: a gold rim, a navy face, "SIDNEY HARBOUR" over "BANK" and laurel sprigs (lit softly after dark)
            var sb = new MB();
            LR(sb, -2.18f, 2.18f, 4.2f, 5.62f, 0.25f, 0.30f, BkGold); LDisc(sb, 0, 5.62f, 2.18f, 0.72f, 0.25f, 0.30f, BkGold, 8);
            LR(sb, -2.06f, 2.06f, 4.32f, 5.62f, 0.30f, 0.33f, BkNavy); LDisc(sb, 0, 5.62f, 2.06f, 0.62f, 0.30f, 0.33f, BkNavy, 8);
            LR(sb, -1.9f, 1.9f, 4.4f, 5.62f, 0.33f, 0.335f, BkNavyDk * 1.05f); LDisc(sb, 0, 5.62f, 1.9f, 0.5f, 0.33f, 0.335f, BkNavyDk * 1.05f, 8);
            foreach (var s in new[] { -1f, 1f })
                for (int k = 0; k < 4; k++) sb.Box(new Vector3(s * (1.52f + k * 0.07f), 4.78f + k * 0.12f, 0.34f), new Vector3(0.3f, 0.07f, 0.02f), BkGold, Quaternion.Euler(0, 0, s * (35 - k * 8)));
            LR(sb, -0.8f, 0.8f, 4.62f, 4.645f, 0.335f, 0.35f, BkGold);
            var sign = Emit(sb, "Bank sign board", b, B);
            if (signFont && sign)
            {
                void Line(string text, float y, float h, Color ink)
                {
                    var tg = new GameObject("Text " + text); tg.transform.SetParent(sign.transform, false);
                    tg.transform.localPosition = new Vector3(0, y, 0.36f); tg.transform.localRotation = Quaternion.Euler(0, 180, 0);
                    var tm = tg.AddComponent<TextMesh>(); tm.text = text; tm.font = signFont; tm.fontSize = 96; tm.characterSize = h / 9.6f;
                    tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = ink;
                    var mr = tg.GetComponent<MeshRenderer>(); mr.sharedMaterial = signFont.material; mr.shadowCastingMode = ShadowCastingMode.Off;
                    tg.AddComponent<SidSignText>();
                }
                Line("SIDNEY HARBOUR", 5.38f, 0.3f, BkGold);
                Line("BANK", 4.95f, 0.52f, H("#F3C95A"));
            }
            BkLog.Add("exterior: walls, hipped slate roof, portico and arched double door, pediment with sign board and shell crest, ATM alcove with awning, niche, 4 side/back windows");
        }

        // ------------------------------------------------------------------ the street front
        static void BkFront(Transform root, Transform b, Transform arrive, out Transform outside)
        {
            var front = new GameObject("Street front").transform; front.SetParent(root);
            var FB = Matrix4x4.TRS(b.position, b.rotation, Vector3.one);
            var fwd = b.forward; fwd.y = 0; fwd.Normalize();
            Vector3 W(float x, float y, float z) => FB.MultiplyPoint3x4(new Vector3(x, y, z));
            float G(float x, float z) { var p = W(x, 0, z); return SidneyCozyTownGround(p.x, p.z) - b.position.y; }
            Quaternion R(float yaw) => FB.rotation * Quaternion.Euler(0, yaw, 0);
            var signLight = CLight(front, "Sign light", W(0, 6.9f, 1.8f), new Color(1f, 0.84f, 0.6f), 4.6f, 0);
            signLight.enabled = false; signLight.gameObject.AddComponent<SidneyLamp>().lightSource = signLight;
            var canopy = CLight(front, "Canopy light", W(0, 2.9f, 0.9f), new Color(1f, 0.8f, 0.55f), 4.5f, 0);
            canopy.enabled = false; canopy.gameObject.AddComponent<SidneyLamp>().lightSource = canopy;
            foreach (var s in new[] { -1f, 1f })
            {
                var ll = CLight(front, "Lantern light", W(-s * 1.85f, 2.2f, 0.6f), new Color(1f, 0.78f, 0.5f), 4.2f, 0);
                ll.enabled = false; ll.gameObject.AddComponent<SidneyLamp>().lightSource = ll;
            }
            var atmLight = CLight(front, "ATM light", W(7.35f * -1f, 1.9f, 0.6f), new Color(0.65f, 0.82f, 1f), 3.2f, 0);
            atmLight.enabled = false; atmLight.gameObject.AddComponent<SidneyLamp>().lightSource = atmLight;

            // ---- the display windows (WIN-2): glass over a shallow lit display, never a room
            var disp = new MB(); var bulbs = new MB();
            int bi = 0;
            foreach (var o in new[] { BkWinL, BkWinR })
            {
                float xa = -o[1], xb = -o[0], cx = (xa + xb) / 2, ww = xb - xa, y0 = o[2], y1 = o[3] + o[4], zb = -BkBayDepth;
                Color back = H("#E9D2A4"), floor = H("#9B6330");
                disp.Box(new Vector3(cx, (y0 + y1) / 2, zb + 0.02f), new Vector3(ww, y1 - y0, 0.03f), back);
                disp.Box(new Vector3(cx, y0 + 0.01f, zb / 2), new Vector3(ww, 0.02f, -zb), floor);
                disp.Box(new Vector3(cx, y1 - 0.01f, zb / 2), new Vector3(ww, 0.02f, -zb), H("#F3E7CE"));
                foreach (var ex in new[] { xa + 0.01f, xb - 0.01f }) disp.Box(new Vector3(ex, (y0 + y1) / 2, zb / 2), new Vector3(0.02f, y1 - y0, -zb), back * 0.95f);
                // a small display: a framed harbour picture, a wooden console with a lamp, a book pile and a plant
                float side = bi == 0 ? 1f : -1f;
                disp.Box(new Vector3(cx + side * 0.3f, 2.0f, zb + 0.05f), new Vector3(1.0f, 0.75f, 0.05f), BkWood);
                disp.Box(new Vector3(cx + side * 0.3f, 2.0f, zb + 0.08f), new Vector3(0.88f, 0.63f, 0.02f), H("#9CCBEF"));
                disp.Box(new Vector3(cx + side * 0.3f, 1.8f, zb + 0.095f), new Vector3(0.88f, 0.2f, 0.02f), H("#5FB0D6"));
                disp.Box(new Vector3(cx + side * 0.15f, 2.1f, zb + 0.1f), new Vector3(0.12f, 0.3f, 0.01f), H("#F8F4EC"));
                disp.Box(new Vector3(cx + side * 0.3f, y0 + 0.5f, zb + 0.22f), new Vector3(1.5f, 0.06f, 0.36f), BkWoodLt);
                disp.Box(new Vector3(cx + side * 0.3f, y0 + 0.25f, zb + 0.22f), new Vector3(1.4f, 0.44f, 0.32f), BkWood);
                float lx = cx - side * 0.75f;
                disp.Cyl(new Vector3(lx, y0 + 0.53f, zb + 0.22f), 0.08f, 0.025f, BkBrass, 10);
                disp.Cyl(new Vector3(lx, y0 + 0.555f, zb + 0.22f), 0.012f, 0.4f, BkBrass, 8);
                bulbs.Cyl(new Vector3(lx, y0 + 0.9f, zb + 0.22f), 0.15f, 0.2f, Color.white, 12, null, 0.1f);
                for (int k = 0; k < 4; k++) disp.Box(new Vector3(cx + side * 0.55f + (k % 2) * 0.03f, y0 + 0.56f + k * 0.04f, zb + 0.25f), new Vector3(0.28f - k * 0.015f, 0.036f, 0.2f), H(LSpines[(k * 3 + bi) % LSpines.Length]), Quaternion.Euler(0, k * 17, 0));
                CModel("cafe_plant_small", front, W(cx - side * 0.2f, y0 + 0.02f, -0.28f), R(bi * 90), 0.9f, false);
                CLight(front, "Display light", W(cx, y1 - 0.4f, -0.25f), new Color(1f, 0.8f, 0.52f), 2.8f, 1.5f);
                var gc = Card(front, "Display glass", W(cx, (y0 + y1) / 2, -0.3f), fwd, Vector3.up, ww, y1 - y0, bkGlassMat);
                gc.shadowCastingMode = ShadowCastingMode.Off;
                bi++;
            }
            Emit(disp, "Display windows", front, FB);
            Emit(bulbs, "Display lamps", front, FB, bkGlow, false);
            var fr = new MB();
            foreach (var o in new[] { BkWinL, BkWinR })
            {
                float xa = -o[1], xb = -o[0], cx = (xa + xb) / 2, hw = (xb - xa) / 2, y0 = o[2], ys = o[3], ry = o[4];
                var M = Matrix4x4.TRS(new Vector3(cx, 0, 0), Quaternion.identity, Vector3.one);
                foreach (var ex in new[] { -1f, 1f }) BoxM(fr, M, new Vector3(ex * hw, (y0 + ys) / 2, 0.02f), new Vector3(0.1f, ys - y0, 0.12f), BkNavy);
                BoxM(fr, M, new Vector3(0, y0 - 0.04f, 0.08f), new Vector3(hw * 2 + 0.24f, 0.08f, 0.24f), BkTrim);
                LArc(fr, M, 0, ys, hw, ry, 0.1f, -0.04f, 0.08f, BkNavy);
                BoxM(fr, M, new Vector3(0, (y0 + ys + ry) / 2, 0.0f), new Vector3(0.06f, ys + ry - y0, 0.06f), BkNavy);
                BoxM(fr, M, new Vector3(-hw / 2, y0 + (ys - y0) * 0.62f, 0.0f), new Vector3(hw, 0.05f, 0.06f), BkNavy);
                BoxM(fr, M, new Vector3(hw / 2, y0 + (ys - y0) * 0.62f, 0.0f), new Vector3(hw, 0.05f, 0.06f), BkNavy);
                BoxM(fr, M, new Vector3(0, ys + ry + 0.04f, 0.06f), new Vector3(0.22f, 0.18f, 0.1f), BkTrim);                       // the keystone
                // flower box under the sill
                BoxM(fr, M, new Vector3(0, y0 - 0.2f, 0.28f), new Vector3(hw * 2 - 0.1f, 0.22f, 0.26f), BkNavyDk);
            }
            Emit(fr, "Display window frames", front, FB);

            // ---- on the pavement: hydrangea planters by the door, hydrangea flower boxes under the windows, a bench, the mat
            foreach (var ex in new[] { -1f, 1f })
            {
                float px = ex * 2.2f, pz = 0.95f;
                var pl = CModel("cafe_planter", front, W(px, G(px, pz), pz), R(0), 0.8f, true, 0.9f);
                if (pl) pl.name = "Planter";
                CModel("cafe_hydrangea", front, W(px, G(px, pz) + FurnF("cafe_planter", "rim", 0.56f) * 0.8f - 0.3f, pz), R(ex * 30), 3.0f, false);
            }
            foreach (var o in new[] { BkWinL, BkWinR })
            {
                float cx = -(o[0] + o[1]) / 2;
                for (int k = 0; k < 3; k++) CModel("cafe_hydrangea", front, W(cx + (k - 1) * 0.85f, o[2] - 0.12f, 0.3f), R(k * 70), 1.1f, false);
            }
            {
                float bx = BkLeftBenchX, bz = 0.95f; var bm = new MB(); float gy = G(bx, bz);
                var P = Matrix4x4.TRS(new Vector3(bx, gy, bz), Quaternion.identity, Vector3.one);
                for (int k = 0; k < 4; k++) BoxM(bm, P, new Vector3(0, 0.45f, -0.18f + k * 0.12f), new Vector3(1.5f, 0.035f, 0.1f), H("#E8A857"));
                for (int k = 0; k < 3; k++) BoxM(bm, P, new Vector3(0, 0.62f + k * 0.12f, -0.27f - k * 0.02f), new Vector3(1.5f, 0.09f, 0.03f), H("#E8A857"));
                foreach (var ex in new[] { -1f, 1f })
                {
                    BoxM(bm, P, new Vector3(ex * 0.7f, 0.22f, 0f), new Vector3(0.05f, 0.44f, 0.5f), H("#2F3238"));
                    BoxM(bm, P, new Vector3(ex * 0.7f, 0.6f, -0.27f), new Vector3(0.05f, 0.8f, 0.05f), H("#2F3238"));
                    BoxM(bm, P, new Vector3(ex * 0.7f, 0.58f, 0f), new Vector3(0.05f, 0.04f, 0.5f), H("#2F3238"));
                }
                var bgo = Emit(bm, "Bench", front, FB);
                if (bgo) { var bc = bgo.AddComponent<BoxCollider>(); bc.size = new Vector3(1.6f, 0.8f, 0.55f); bc.center = bgo.transform.InverseTransformPoint(W(bx, gy + 0.4f, bz - 0.1f)); }
                foreach (var dx in new[] { -0.4f, 0.4f })
                    Seat(front, front.InverseTransformPoint(W(bx + dx, gy, bz)), (FB.rotation).eulerAngles.y - front.eulerAngles.y, "Bench", 0.45f);
            }
            Card(front, "Doormat", W(0, G(0, 1.0f) + 0.012f, 1.0f), Vector3.up, -fwd, 1.6f, 0.8f, cafeMat).shadowCastingMode = ShadowCastingMode.Off;

            // ---- the door, the badge
            var door = b.TransformPoint(new Vector3(0, 0, 0.07f)); door.y = SidneyCozyTownGround(door.x, door.z);
            outside = Spot(front, "Outside " + BkRootName, door + fwd * 1.8f + Vector3.up * 0.05f, Quaternion.LookRotation(fwd).eulerAngles.y);
            Door(front, door + fwd * 0.6f + Vector3.up * 1.0f, BkRootName, "Go inside", arrive, true, 2.2f);
            Marker(front, door + Vector3.up * 3.35f + fwd * 2.4f, SidStore.Kind.Shop);
            BkLog.Add("street front: sign, display bays 2, planters 2 + flower boxes, bench (2 seats), ATM, doormat, door and badge");
        }
        const float BkLeftBenchX = 4.7f;       // local x of the bench: in front of the left window (u -4.7)
    }
}
