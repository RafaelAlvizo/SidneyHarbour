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
    /// <summary>The Stitchery's room, below the town: the approved room plan, 13.6 m wide and 9.6 m deep.  Room space: origin at the
    /// floor's centre, +z towards the street and the door.  Plans are drawn in (u, db): u is the viewer's right as you walk in and
    /// face the back wall (x = -u), db the distance from the back wall (z = -hd + db).
    /// Back wall: the checkout counter in an arched alcove (shelves, a hoop, the sign) with small shelves either side.  Left wall: the
    /// thread wall (a rainbow of spools over drawers), then the hoop and pattern display.  Right wall: the fabric shelves (bolts and
    /// folded fabric).  Back right: the workshop (a table with four chairs on a lavender rug, an easel).  Middle: two central display
    /// tables on a lavender rug, a loop of aisles round them.  Front: the maroon double door between two display platforms under the
    /// street windows.</summary>
    public static partial class SidneyPolish
    {
        const float StHW = 6.8f, StHD = 4.8f, StH = 4.2f;
        static readonly Color StFloorA = H("#D9985C"), StFloorB = H("#CF8E52"), StBeam = H("#DDB07A"), StLavRug = H("#C9BCE3"), StLavRugBorder = H("#EFE4D2");

        static Room StRoom(Transform root, Vector3 above, float yaw, out Transform arrive, out Transform roomRoot)
        {
            roomRoot = new GameObject("Room").transform; roomRoot.SetParent(root); roomRoot.gameObject.AddComponent<SidRoom>();
            float hw = StHW, hd = StHD, h = StH;
            var r = new Room { frame = Matrix4x4.TRS(new Vector3(above.x, StRoomY, above.z), Quaternion.Euler(0, yaw, 0), Vector3.one), hw = hw, hd = hd, height = h, doorX = 0 };
            roomRoot.position = r.frame.GetColumn(3); roomRoot.rotation = r.frame.rotation;
            var F = r.frame; float t = 0.14f;
            Wall(roomRoot, F, new Vector3(0, -0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), "Floor");
            Wall(roomRoot, F, new Vector3(0, h + 0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), "Ceiling");
            foreach (var sx in new[] { -1f, 1f }) Wall(roomRoot, F, new Vector3(sx * (hw + t / 2), h / 2, 0), new Vector3(t, h, hd * 2));
            foreach (var sz in new[] { -1f, 1f }) Wall(roomRoot, F, new Vector3(0, h / 2, sz * (hd + t / 2)), new Vector3(hw * 2 + t * 2, h, t));
            arrive = Spot(roomRoot, "Arrive", r.L(0, 0.05f, hd - 0.7f), r.Yaw(180));
            StShell(roomRoot, r);
            StFurnish(roomRoot, r);
            return r;
        }

        static void StShell(Transform parent, Room r)
        {
            float hw = StHW, hd = StHD, h = StH;
            var F = r.frame;
            var sh = new MB();
            // ---- floor planks (honey), peach walls over a sage dado, ceiling
            int np = 34; float pw = 2 * hw / np;
            for (int i = 0; i < np; i++) { var c = (i % 2 == 0 ? StFloorA : StFloorB) * (0.96f + 0.08f * (float)libRng.NextDouble()); LR(sh, -hw + i * pw + 0.004f, -hw + (i + 1) * pw - 0.004f, -0.04f, 0f, -hd, hd, c); }
            LR(sh, -hw - 0.1f, hw + 0.1f, 0, h, -hd - 0.1f, -hd, StPeach); LR(sh, -hw - 0.1f, hw + 0.1f, 0, h, hd, hd + 0.1f, StPeach);
            LR(sh, -hw - 0.1f, -hw, 0, h, -hd, hd, StPeach); LR(sh, hw, hw + 0.1f, 0, h, -hd, hd, StPeach);
            LR(sh, -hw - 0.1f, hw + 0.1f, h, h + 0.1f, -hd - 0.1f, hd + 0.1f, H("#FAEEDC"));
            void Ring(float y0, float y1, float d, Color c)
            {
                LR(sh, -hw, hw, y0, y1, -hd, -hd + d, c); LR(sh, -hw, hw, y0, y1, hd - d, hd, c);
                LR(sh, -hw, -hw + d, y0, y1, -hd, hd, c); LR(sh, hw - d, hw, y0, y1, -hd, hd, c);
            }
            Ring(0.1f, 1.05f, 0.04f, StSage); Ring(0f, 0.1f, 0.05f, StWoodDk); Ring(1.05f, 1.12f, 0.07f, StTrim); Ring(h - 0.2f, h, 0.1f, StTrim);
            // coffered ceiling: light wood beams across and along
            foreach (var db in new[] { 1.0f, 3.3f, 5.6f, 7.9f }) LR(sh, -hw, hw, h - 0.28f, h, -hd + db - 0.16f, -hd + db + 0.16f, StBeam);
            foreach (var u in new[] { -5.0f, -2.5f, 0f, 2.5f, 5.0f }) LR(sh, -u - 0.1f, -u + 0.1f, h - 0.2f, h - 0.28f, -hd, hd, StBeam * 0.96f);
            // the front door seen from inside: a maroon double door, six panes a leaf, brass pulls, a white frame
            {
                float dh = 0.85f, dt = 2.55f, z0 = hd - 0.07f;
                LR(sh, -dh - 0.12f, -dh, 0f, dt, z0, hd, StTrim); LR(sh, dh, dh + 0.12f, 0f, dt, z0, hd, StTrim); LR(sh, -dh - 0.12f, dh + 0.12f, dt, dt + 0.12f, z0, hd, StTrim);
                foreach (var s in new[] { -1f, 1f })
                {
                    float x0 = s > 0 ? 0.015f : -dh, x1 = s > 0 ? dh : -0.015f, mid = (x0 + x1) / 2;
                    LR(sh, x0, x1, 0f, dt, z0 + 0.01f, hd - 0.02f, StMaroon);
                    LR(sh, x0 + 0.12f, x1 - 0.12f, 0.95f, 2.3f, z0, z0 + 0.012f, StGlassCol);
                    LR(sh, x0 + 0.1f, x1 - 0.1f, 0.4f, 0.85f, z0, z0 + 0.012f, StMaroonDk);
                    LR(sh, mid - 0.018f, mid + 0.018f, 0.95f, 2.3f, z0 - 0.015f, z0 + 0.012f, StMaroonDk);
                    for (int k = 1; k < 3; k++) { float y = 0.95f + k * (2.3f - 0.95f) / 3f; LR(sh, x0 + 0.12f, x1 - 0.12f, y - 0.018f, y + 0.018f, z0 - 0.015f, z0 + 0.012f, StMaroonDk); }
                    float hp = s > 0 ? 0.1f : -0.1f; LR(sh, hp - 0.02f, hp + 0.02f, 0.9f, 1.55f, z0 - 0.07f, z0 - 0.01f, StBrass);
                }
            }
            Emit(sh, "Stitchery shell", parent, F);
            // ---- the two street windows above the display platforms (the street seen through them)
            var wm = new MB();
            foreach (var u in new[] { -3.8f, 3.8f })
                LRoomWindow(parent, r, wm, Matrix4x4.TRS(new Vector3(-u, 0, hd), Quaternion.Euler(0, 180, 0), Vector3.one), 1.5f, 1.2f, 2.6f, 0f, cafeDay, "front");
            Emit(wm, "Stitchery window frames", parent, F);
        }

        // ------------------------------------------------------------------ small pieces of needlework
        static Color StHue(float t, float s = 0.6f, float v = 0.95f) => Color.HSVToRGB(Mathf.Repeat(t, 1f), s, v);

        /// <summary>A spool of thread standing on a shelf (a coloured cylinder between two cream flanges).</summary>
        static void StSpool(MB mb, Matrix4x4 M, Vector3 baseLocal, Color col)
        {
            var p = M.MultiplyPoint3x4(baseLocal);
            mb.Cyl(p, 0.036f, 0.095f, col, 8);
            mb.Cyl(p, 0.043f, 0.012f, StCream, 8); mb.Cyl(p + Vector3.up * 0.083f, 0.043f, 0.012f, StCream, 8);
        }

        /// <summary>A shelving unit: M puts its floor centre at the origin and +z at the front; <paramref name="y0"/> is the first shelf.
        /// <paramref name="fill"/> (tier, yFloor, tierHeight) puts things on each tier.</summary>
        static void StShelf(MB mb, Matrix4x4 M, float w, float h, float d, float y0, int tiers, Color frame, Action<int, float, float> fill)
        {
            foreach (var s in new[] { -1f, 1f }) BoxM(mb, M, new Vector3(s * (w / 2 - 0.02f), h / 2, 0), new Vector3(0.04f, h, d), frame);
            BoxM(mb, M, new Vector3(0, h / 2, -d / 2 + 0.01f), new Vector3(w - 0.04f, h, 0.02f), frame * 0.85f);
            BoxM(mb, M, new Vector3(0, h - 0.02f, 0.01f), new Vector3(w + 0.04f, 0.05f, d + 0.04f), StWoodLt);
            float gap = (h - y0 - 0.05f) / tiers;
            for (int i = 0; i < tiers; i++)
            {
                float y = y0 + i * gap;
                BoxM(mb, M, new Vector3(0, y + 0.015f, 0), new Vector3(w - 0.08f, 0.03f, d - 0.03f), frame);
                fill?.Invoke(i, y + 0.03f, gap - 0.05f);
            }
        }

        static void StBolt(MB mb, Vector3 pos, float h, Color a, Color b)
        {
            mb.Cyl(pos, 0.095f, h, a, 10);
            for (int k = 0; k < 4; k++) mb.Cyl(pos + Vector3.up * (h * 0.15f + k * h * 0.22f), 0.098f, h * 0.06f, b, 10);
            mb.Cyl(pos + Vector3.up * h, 0.05f, 0.03f, StCream, 8);
        }

        static void StJar(MB mb, Vector3 pos, float r, float hgt, Color fillCol)
        {
            mb.Cyl(pos, r, hgt * 0.8f, fillCol, 10); mb.Cyl(pos + Vector3.up * hgt * 0.8f, r * 0.92f, hgt * 0.12f, H("#E8F0F2"), 10); mb.Cyl(pos + Vector3.up * hgt * 0.92f, r * 0.7f, hgt * 0.08f, StBrass, 8);
        }

        static void StFurnish(Transform parent, Room r)
        {
            float hw = StHW, hd = StHD, h = StH;
            var F = r.frame; var rot = F.rotation;
            Vector3 P(float u, float y, float db) => new Vector3(-u, y, -hd + db);               // plan to room space
            Vector3 Wl(Vector3 l) => F.MultiplyPoint3x4(l);
            Quaternion Look(Vector3 from, Vector3 to) { var d = to - from; d.y = 0; return Quaternion.LookRotation(d.normalized); }
            Quaternion Fc(Quaternion local) => rot * local;
            void B(MB mb, float u0, float u1, float y0, float y1, float db0, float db1, Color c) => BkBox(mb, hd, u0, u1, y0, y1, db0, db1, c);
            float chairTop = FurnF("cafe_chair", "seat_top", 0.5f), chairSit = FurnSits("cafe_chair")[0].y;
            var walls = new MB(); var wood = new MB(); var rugs = new MB(); var decor = new MB(); var glows = new MB(); var counter = new MB(); var items = new MB();
            var seats = new List<SidInteractable>();
            void Solid(Vector3 centre, Vector3 size, string name) => Wall(parent, F, centre, size, name);
            void SolidU(float u0, float u1, float y1, float db0, float db1, string name) => Solid(P((u0 + u1) / 2, y1 / 2, (db0 + db1) / 2), new Vector3(u1 - u0, y1, db1 - db0), name);
            Matrix4x4 Mat(float u, float db, float yaw) => Matrix4x4.TRS(P(u, 0, db), Quaternion.Euler(0, yaw, 0), Vector3.one);
            Color[] pastel = { H("#F2A3A3"), H("#C9AEDD"), H("#9DB6DB"), H("#F4D589"), H("#A9CBA0"), H("#F08CB5"), H("#EBD3B0"), H("#F7B6C5") };
            // a rug in plan space: a cream border and a lavender field, with a little diamond motif row
            void Rug(float u0, float u1, float db0, float db1)
            {
                B(rugs, u0, u1, 0.003f, 0.013f, db0, db1, StLavRugBorder); B(rugs, u0 + 0.13f, u1 - 0.13f, 0.013f, 0.02f, db0 + 0.13f, db1 - 0.13f, StLavRug);
                B(rugs, u0 + 0.3f, u1 - 0.3f, 0.02f, 0.024f, db0 + 0.3f, db0 + 0.34f, StLavRugBorder); B(rugs, u0 + 0.3f, u1 - 0.3f, 0.02f, 0.024f, db1 - 0.34f, db1 - 0.3f, StLavRugBorder);
                int n = Mathf.Max(3, Mathf.RoundToInt((u1 - u0) / 0.8f));
                for (int k = 0; k < n; k++) { float uu = u0 + (k + 0.5f) * (u1 - u0) / n; decor.Box(P(uu, 0.03f, db0 + 0.2f), new Vector3(0.14f, 0.006f, 0.14f), StLavDk, Quaternion.Euler(0, 45, 0)); decor.Box(P(uu, 0.03f, db1 - 0.2f), new Vector3(0.14f, 0.006f, 0.14f), StLavDk, Quaternion.Euler(0, 45, 0)); }
            }

            // =========================================== the back wall: the checkout counter in an arched alcove
            {
                float aw = 2.5f;                                                                 // the alcove's half-width
                B(walls, -aw, aw, 0.1f, 2.7f, 0f, 0.08f, H("#F0CDA6")); LDisc(walls, 0, 2.7f, aw, 0.9f, -hd, -hd + 0.08f, H("#F0CDA6"), 14);
                foreach (var s in new[] { -1f, 1f }) B(walls, s > 0 ? aw : -aw - 0.28f, s > 0 ? aw + 0.28f : -aw, 0.1f, 3.35f, 0f, 0.16f, StTrim);
                LDisc(walls, 0, 2.7f, aw + 0.28f, 1.12f, -hd, -hd + 0.05f, StTrim, 14); LDisc(walls, 0, 2.7f, aw, 0.9f, -hd + 0.05f, -hd + 0.09f, H("#F0CDA6"), 14);
                // the sign: a maroon plaque "The Stitchery" with a hoop over it
                var plateAt = P(0, 2.45f, 0.1f);
                BkPlate(decor, plateAt, Vector3.forward, 2.1f, 0.55f);
                decor.Box(plateAt + new Vector3(0, 0, 0.062f), new Vector3(2.1f, 0.55f, 0.012f), StMaroon);
                BkText(parent, F, "The Stitchery", plateAt + new Vector3(0, 0, 0.074f), Vector3.forward, 0.3f, StCream);
                StHoop(decor, P(0, 3.15f, 0.12f), Vector3.forward, 0.3f, H("#EE8AA8"));
                // shelves inside the alcove: two wood shelves with jars, boxes, thread
                foreach (var sy in new[] { 1.45f, 1.95f }) B(wood, -aw + 0.15f, aw - 0.15f, sy, sy + 0.035f, 0.08f, 0.42f, StWoodLt);
                for (int k = 0; k < 9; k++)
                {
                    float uu = -aw + 0.4f + k * (2 * aw - 0.8f) / 8f;
                    if (k % 3 == 0) StJar(items, P(uu, 1.485f, 0.27f), 0.07f, 0.2f, pastel[k % pastel.Length]);
                    else if (k % 3 == 1) B(items, uu - 0.12f, uu + 0.12f, 1.485f, 1.65f, 0.15f, 0.38f, pastel[(k + 3) % pastel.Length]);
                    else for (int q = 0; q < 3; q++) items.Cyl(P(uu - 0.1f + q * 0.1f, 1.485f, 0.27f), 0.036f, 0.095f, StHue(q * 0.3f + k * 0.11f), 8);
                    if (k % 2 == 0) items.Cyl(P(uu, 1.995f, 0.27f), 0.036f, 0.095f, StHue(k * 0.13f), 8); else B(items, uu - 0.1f, uu + 0.1f, 1.995f, 2.12f, 0.15f, 0.38f, pastel[(k + 1) % pastel.Length]);
                }
                // the counter: maroon panelled body, a cream top, a register, a brass lamp, hydrangeas, pattern cards, a bell
                float cu0 = -1.9f, cu1 = 1.9f, cdb0 = 1.2f, cdb1 = 2.3f;
                B(counter, cu0, cu1, 0.1f, 0.98f, cdb0, cdb1, StMaroon);
                B(counter, cu0 - 0.04f, cu1 + 0.04f, 0f, 0.1f, cdb0 - 0.04f, cdb1 + 0.04f, StMaroonDk);
                B(counter, cu0 - 0.08f, cu1 + 0.08f, 0.98f, 1.05f, cdb0 - 0.06f, cdb1 + 0.1f, StCream);
                for (int k = 0; k < 4; k++) { float pc = cu0 + 0.15f + k * (cu1 - cu0 - 0.3f) / 4f; B(counter, pc, pc + (cu1 - cu0 - 0.3f) / 4f - 0.08f, 0.22f, 0.86f, cdb1, cdb1 + 0.025f, StMaroonLt); }
                B(counter, -0.3f, 0.3f, 1.05f, 1.12f, cdb0 + 0.3f, cdb0 + 0.7f, H("#2E3138")); B(counter, -0.27f, 0.27f, 1.12f, 1.42f, cdb0 + 0.62f, cdb0 + 0.66f, H("#2E3138")); B(counter, -0.24f, 0.24f, 1.15f, 1.39f, cdb0 + 0.66f, cdb0 + 0.68f, H("#8EC1D8"));
                B(counter, -0.2f, 0.2f, 1.05f, 1.12f, cdb0 + 0.7f, cdb0 + 0.85f, H("#4A4F58"));                              // the register's drawer and keys
                counter.Cyl(P(-1.3f, 1.05f, cdb0 + 0.4f), 0.09f, 0.03f, StBrass, 12); counter.Cyl(P(-1.3f, 1.08f, cdb0 + 0.4f), 0.012f, 0.32f, StBrass, 8); glows.Cyl(P(-1.3f, 1.34f, cdb0 + 0.4f), 0.17f, 0.2f, Color.white, 12, null, 0.1f);
                CModel("cafe_hydrangea", parent, Wl(P(1.35f, 1.05f, cdb0 + 0.4f)), Fc(Quaternion.identity), 0.9f, false);
                counter.Cyl(P(0.75f, 1.05f, cdb0 + 0.85f), 0.045f, 0.04f, StBrass, 10); counter.Sphere(P(0.75f, 1.1f, cdb0 + 0.85f), 0.04f, StBrass, 8);       // a bell
                for (int k = 0; k < 3; k++) B(counter, -1.55f + k * 0.12f, -1.55f + k * 0.12f + 0.1f, 1.05f, 1.2f, cdb0 + 0.7f, cdb0 + 0.9f, pastel[k * 2 % pastel.Length]);
                SolidU(cu0 - 0.08f, cu1 + 0.08f, 1.1f, cdb0 - 0.06f, cdb1 + 0.1f, "Checkout counter");
                // the shelves either side of the alcove: tall cabinets with jars and thread
                foreach (var cu in new[] { -3.6f, 3.4f })
                {
                    var M = Mat(cu, 0.32f, 0f);
                    StShelf(wood, M, 1.0f, 2.3f, 0.5f, 0.5f, 4, StWoodDk, (tier, yf, th) =>
                    {
                        for (int k = 0; k < 4; k++) { var bp = new Vector3(-0.33f + k * 0.22f, yf, 0.0f); if ((k + tier) % 2 == 0) { var pp = M.MultiplyPoint3x4(bp); StJar(items, pp, 0.07f, 0.2f, pastel[(k * 3 + tier) % pastel.Length]); } else BoxM(items, M, bp + new Vector3(0, 0.09f, 0), new Vector3(0.2f, 0.18f, 0.28f), pastel[(k + tier * 2) % pastel.Length]); }
                    });
                    Solid(P(cu, 1.15f, 0.32f), new Vector3(1.0f, 2.3f, 0.5f), "Shelf");
                }
                var cp = StPoint(parent, "counter", "Checkout counter", "Speak", Wl(P(0, 1.0f, cdb1 + 0.7f)), 1.7f);
                BkSconce(parent, F, P(-2.85f, 2.45f, 0f), Vector3.forward); BkSconce(parent, F, P(2.85f, 2.45f, 0f), Vector3.forward);
                BkPendant(parent, F, decor, glows, 0f, -hd + 1.8f, 0.95f, 0.36f, 0.85f);
                StZone(parent, "checkout", SidStitcheryZone.Kind.Checkout, F, P(0, 0, 1.6f), new Vector3(5.2f, 3f, 3.6f), new[] { cp });
            }

            // =========================================== the thread wall (left wall): a rainbow of spools over a run of sage drawers
            {
                float db0 = 0.5f, db1 = 4.2f, w = db1 - db0;
                var M = Mat(-(hw - 0.3f), (db0 + db1) / 2, -90f);
                B(wood, -hw, -hw + 0.6f, 0f, 0.95f, db0, db1, StSage); B(wood, -hw, -hw + 0.62f, 0.95f, 1.0f, db0 - 0.02f, db1 + 0.02f, StWoodLt);          // the drawer base
                for (int k = 0; k < 5; k++) { float dc = db0 + 0.3f + k * (w - 0.6f) / 4f; B(wood, -hw + 0.6f, -hw + 0.63f, 0.2f, 0.8f, dc - 0.3f, dc + 0.3f, StSageDk); B(wood, -hw + 0.63f, -hw + 0.66f, 0.48f, 0.54f, dc - 0.07f, dc + 0.07f, StBrass); }
                var M2 = Matrix4x4.TRS(P(-(hw - 0.25f), 0.95f, (db0 + db1) / 2), Quaternion.Euler(0, -90, 0), Vector3.one);
                StShelf(wood, M2, w, 1.8f, 0.5f, 0.0f, 6, StWood, (tier, yf, th) =>
                {
                    for (int row = 0; row < 2; row++)
                        for (float x = -w / 2 + 0.1f; x < w / 2 - 0.1f; x += 0.078f)
                            StSpool(items, M2, new Vector3(x, yf, -0.07f + row * 0.15f), StHue((x + w / 2) / w * 0.92f + tier * 0.025f, 0.62f, 0.95f - (row * 0.05f)));
                });
                Solid(P(-(hw - 0.3f), 1.35f, (db0 + db1) / 2), new Vector3(0.6f, 2.7f, w), "Thread wall");
                var tp = StPoint(parent, "thread", "Thread wall", "Browse", Wl(P(-(hw - 1.7f), 1.0f, (db0 + db1) / 2)), 1.8f);
                BkSconce(parent, F, new Vector3(hw, 2.9f, -hd + 0.5f), Vector3.left); BkSconce(parent, F, new Vector3(hw, 2.9f, -hd + 4.0f), Vector3.left);
                CModel("cafe_plant_tall", parent, Wl(P(-hw + 0.6f, 0, 4.7f)), Fc(Look(P(-hw + 0.6f, 0, 4.7f), P(0, 0, 5f))), 1f, true, 0.45f);
                BkPendant(parent, F, decor, glows, 4.3f, -hd + 2.35f, 0.9f, 0.34f, 0.8f);
                StZone(parent, "threads", SidStitcheryZone.Kind.Threads, F, P(-(hw - 1.5f), 0, 2.35f), new Vector3(3.4f, 3f, 4.4f), new[] { tp });
            }

            // =========================================== the hoop and pattern display (left wall, in front of the thread wall)
            {
                float db0 = 5.2f, db1 = 8.6f, w = db1 - db0;
                // the display wall: a sage panel with a grid of embroidery hoops, framed patterns, a low shelf of pattern books below
                B(wood, -hw, -hw + 0.08f, 0.7f, 2.5f, db0, db1, StSage); B(wood, -hw, -hw + 0.12f, 2.5f, 2.56f, db0 - 0.05f, db1 + 0.05f, StWoodLt); B(wood, -hw, -hw + 0.12f, 0.64f, 0.7f, db0 - 0.05f, db1 + 0.05f, StWoodLt);
                var hoopCol = new[] { H("#EE8AA8"), H("#C9AEDD"), H("#F4C542"), H("#7FB5A6"), H("#F2A3A3"), H("#9DB6DB") };
                int hi = 0;
                foreach (var hy in new[] { 2.05f, 1.35f })
                    for (int k = 0; k < 3; k++) { StHoop(decor, new Vector3(hw - 0.12f, hy, -hd + db0 + 0.55f + k * 1.15f), Vector3.left, 0.3f - (k % 2) * 0.04f, hoopCol[hi++ % hoopCol.Length]); }
                // the low pattern shelf: a wood unit with standing pattern cards and a few folded things
                B(wood, -hw + 0.15f, -hw + 0.8f, 0f, 0.62f, db0 + 0.2f, db1 - 0.2f, StWood); B(wood, -hw + 0.12f, -hw + 0.84f, 0.62f, 0.67f, db0 + 0.17f, db1 - 0.17f, StWoodLt);
                for (int k = 0; k < 9; k++) B(items, -hw + 0.22f, -hw + 0.7f, 0.67f, 0.67f + 0.28f + (k % 3) * 0.02f, db0 + 0.35f + k * (w - 0.8f) / 9f, db0 + 0.35f + k * (w - 0.8f) / 9f + 0.12f, pastel[k % pastel.Length]);
                Solid(P(-hw + 0.45f, 0.35f, (db0 + db1) / 2), new Vector3(0.7f, 0.7f, w - 0.3f), "Pattern shelf");
                CModel("cafe_plant_small", parent, Wl(P(-hw + 0.3f, 0.67f, db0 + 0.6f)), Fc(Quaternion.identity), 0.7f, false);
                CModel("cafe_plant_tall", parent, Wl(P(-hw + 0.55f, 0, db1 + 0.35f)), Fc(Look(P(-hw + 0.55f, 0, db1 + 0.35f), P(0, 0, 6f))), 1f, true, 0.45f);
                BkPainting(decor, new Vector3(hw - 0.06f, 2.9f, -hd + 6.9f), Vector3.left, 1.2f, 0.7f, 1);
                var hp = StPoint(parent, SidStitchery.DesignsPoint, SidStitchery.DesignsLabel, SidStitchery.DesignsVerb, Wl(P(-hw + 1.7f, 1.0f, (db0 + db1) / 2)), 1.7f);
                StZone(parent, "hoops", SidStitcheryZone.Kind.Hoops, F, P(-hw + 1.4f, 0, (db0 + db1) / 2), new Vector3(2.8f, 3f, 4.0f), new[] { hp });
            }

            // =========================================== the fabric shelves (right wall): standing bolts on a rack, folded fabrics in front
            {
                float db0 = 4.9f, db1 = 8.4f, w = db1 - db0;
                var M = Matrix4x4.TRS(P(hw - 0.3f, 0, (db0 + db1) / 2), Quaternion.Euler(0, 90, 0), Vector3.one);
                StShelf(wood, M, w, 2.5f, 0.6f, 0.45f, 1, StWood, null);
                B(wood, hw - 0.62f, hw, 0f, 0.45f, db0, db1, StSage); B(wood, hw - 0.64f, hw - 0.62f, 0.15f, 0.35f, db0 + 0.2f, db1 - 0.2f, StSageDk);
                int nb = Mathf.FloorToInt(w / 0.21f);
                for (int k = 0; k < nb; k++)
                {
                    float dbk = db0 + 0.15f + k * (w - 0.3f) / (nb - 1);
                    StBolt(items, P(hw - 0.3f, 0.5f, dbk), 1.85f - (k % 3) * 0.08f, pastel[(k * 3) % pastel.Length], pastel[(k * 3 + 4) % pastel.Length] * 0.9f);
                }
                // the folded-fabric unit in front: four tiers of folded stacks, a basket of rolled fabric at the end
                float fu = hw - 1.95f;                                             // moved 0.8 m into the room, off the rack
                var M3 = Matrix4x4.TRS(P(fu, 0, (db0 + db1) / 2 - 0.1f), Quaternion.Euler(0, 90, 0), Vector3.one);
                float fw = w - 0.7f;
                StShelf(wood, M3, fw, 0.9f, 0.55f, 0.15f, 3, StWood, (tier, yf, th) =>
                {
                    int ns = 5;
                    for (int k = 0; k < ns; k++)
                        for (int q = 0; q < 3; q++)
                            BoxM(items, M3, new Vector3(-fw / 2 + 0.3f + k * (fw - 0.4f) / ns, yf + 0.03f + q * 0.05f, 0.0f), new Vector3((fw - 0.4f) / ns - 0.05f, 0.045f, 0.4f), pastel[(k * 2 + tier + q) % pastel.Length] * (q % 2 == 0 ? 1f : 0.93f));
                });
                var bk = P(fu, 0, db1 - 0.1f + 0.45f);
                items.Cyl(bk, 0.24f, 0.4f, H("#B98A4E"), 12, null, 0.28f);
                for (int k = 0; k < 4; k++) items.Cyl(bk + new Vector3(-0.1f + k * 0.07f, 0.35f, ((k % 2) * 2 - 1) * 0.05f), 0.06f, 0.45f, pastel[(k * 2) % pastel.Length], 8, Quaternion.Euler(8 * (k - 1.5f), 0, 6 * (k - 1.5f)));
                Solid(P(hw - 0.3f, 1.25f, (db0 + db1) / 2), new Vector3(0.6f, 2.5f, w), "Fabric rack"); Solid(P(fu, 0.45f, (db0 + db1) / 2 - 0.1f), new Vector3(0.55f, 0.9f, fw), "Folded fabrics");
                CModel("cafe_plant_tall", parent, Wl(P(hw - 0.5f, 0, 4.4f)), Fc(Look(P(hw - 0.5f, 0, 4.4f), P(0, 0, 6f))), 1f, true, 0.45f);
                CModel("cafe_plant_tall", parent, Wl(P(hw - 0.5f, 0, 8.95f)), Fc(Look(P(hw - 0.5f, 0, 8.95f), P(0, 0, 6f))), 1f, true, 0.45f);
                BkPainting(decor, new Vector3(-hw + 0.06f, 2.95f, -hd + 6.6f), Vector3.right, 1.2f, 0.7f);
                BkSconce(parent, F, new Vector3(-hw, 2.9f, -hd + 5.1f), Vector3.right); BkSconce(parent, F, new Vector3(-hw, 2.9f, -hd + 8.2f), Vector3.right);
                var fp = StPoint(parent, "fabric", "Fabric shelves", "Browse", Wl(P(hw - 3.2f, 1.0f, (db0 + db1) / 2)), 1.8f);
                BkPendant(parent, F, decor, glows, -4.9f, -hd + 6.65f, 0.9f, 0.34f, 0.8f);
                StZone(parent, "fabrics", SidStitcheryZone.Kind.Fabrics, F, P(hw - 2.3f, 0, (db0 + db1) / 2), new Vector3(3.4f, 3f, 4.2f), new[] { fp });
            }

            // =========================================== the workshop (back right): a table with four chairs on a lavender rug, an easel
            {
                Rug(2.9f, 6.2f, 0.9f, 4.4f);
                float tu0 = 3.7f, tu1 = 5.5f, tdb0 = 1.95f, tdb1 = 3.05f;
                B(wood, tu0, tu1, 0.72f, 0.78f, tdb0, tdb1, StWoodLt);
                foreach (var (lu, ldb) in new[] { (tu0 + 0.08f, tdb0 + 0.08f), (tu1 - 0.12f, tdb0 + 0.08f), (tu0 + 0.08f, tdb1 - 0.12f), (tu1 - 0.12f, tdb1 - 0.12f) }) B(wood, lu, lu + 0.07f, 0f, 0.72f, ldb, ldb + 0.07f, StWood);
                B(wood, tu0 + 0.08f, tu1 - 0.08f, 0.5f, 0.54f, tdb0 + 0.1f, tdb1 - 0.1f, StWood * 0.95f);
                // on the table: a green cutting mat, scissors in a cup, spools, pattern cards, a little pot of flowers
                B(items, tu0 + 0.15f, tu0 + 0.75f, 0.78f, 0.795f, tdb0 + 0.2f, tdb1 - 0.2f, H("#7FA879"));
                items.Cyl(P(tu0 + 0.95f, 0.78f, tdb0 + 0.3f), 0.05f, 0.11f, H("#B8BEC7"), 10); items.Box(P(tu0 + 0.95f, 0.93f, tdb0 + 0.3f), new Vector3(0.02f, 0.1f, 0.02f), StBrass, Quaternion.Euler(0, 0, 12));
                for (int k = 0; k < 4; k++) items.Cyl(P(tu0 + 1.1f + k * 0.1f, 0.78f, tdb1 - 0.3f), 0.036f, 0.095f, StHue(k * 0.22f + 0.1f), 8);
                for (int k = 0; k < 3; k++) B(items, tu0 + 1.25f, tu0 + 1.55f, 0.78f + k * 0.012f, 0.79f + k * 0.012f, tdb0 + 0.55f - k * 0.02f, tdb0 + 0.85f - k * 0.02f, pastel[(k * 2 + 1) % pastel.Length]);
                CModel("cafe_hydrangea", parent, Wl(P(tu1 - 0.2f, 0.78f, (tdb0 + tdb1) / 2)), Fc(Quaternion.identity), 0.45f, false);
                SolidU(tu0, tu1, 0.8f, tdb0, tdb1, "Workshop table");
                foreach (var (cu, cdb) in new[] { (4.15f, 1.5f), (5.05f, 1.5f), (4.15f, 3.5f), (5.05f, 3.5f) })
                {
                    var at = P(cu, 0, cdb); var q = Fc(Look(at, P(cu, 0, (tdb0 + tdb1) / 2)));
                    var ch = CModel("cafe_chair", parent, Wl(at), q, 1f, true, 0.75f, 0.55f); if (ch) { ch.name = "Workshop chair"; BkTint(ch, stUphLav); }
                    seats.Add(StSeat(parent, Wl(at) + q * new Vector3(0, 0, chairSit), q, "Chair", chairTop, 0.85f));
                }
                // the easel with a pattern board (facing the room), a plant
                var EM = Matrix4x4.TRS(P(6.15f, 0, 1.6f), Quaternion.Euler(0, 90, 0), Vector3.one);
                BoxM(wood, EM, new Vector3(-0.35f, 0.75f, -0.1f), new Vector3(0.05f, 1.55f, 0.05f), StWoodDk); BoxM(wood, EM, new Vector3(0.35f, 0.75f, -0.1f), new Vector3(0.05f, 1.55f, 0.05f), StWoodDk);
                BoxM(wood, EM, new Vector3(0, 0.8f, -0.25f), new Vector3(0.05f, 1.6f, 0.05f), StWoodDk);
                BoxM(wood, EM, new Vector3(0, 1.1f, 0.0f), new Vector3(0.9f, 0.9f, 0.04f), StCream);
                for (int k = 0; k < 4; k++) BoxM(items, EM, new Vector3(-0.22f + (k % 2) * 0.44f, 1.3f - (k / 2) * 0.4f, 0.03f), new Vector3(0.36f, 0.32f, 0.01f), pastel[(k * 2 + 1) % pastel.Length]);
                BoxM(wood, EM, new Vector3(0, 0.62f, 0.02f), new Vector3(0.95f, 0.05f, 0.1f), StWoodDk);
                Solid(P(6.15f, 0.8f, 1.6f), new Vector3(0.5f, 1.6f, 0.9f), "Easel");
                CModel("cafe_plant_tall", parent, Wl(P(6.3f, 0, 0.7f)), Fc(Look(P(6.3f, 0, 0.7f), P(0, 0, 5f))), 1f, true, 0.45f);
                BkPainting(decor, P(5.0f, 2.35f, 0.06f), Vector3.forward, 1.0f, 0.7f); BkSconce(parent, F, P(6.2f, 2.5f, 0f), Vector3.forward);
                var wp = StPoint(parent, "craft", "Workshop table", "Look", Wl(P(4.6f, 1.0f, 2.5f)), 2.0f);
                BkPendant(parent, F, decor, glows, -4.6f, -hd + 2.5f, 0.9f, 0.34f, 0.85f);
                StZone(parent, "workshop", SidStitcheryZone.Kind.Workshop, F, P(4.6f, 0, 2.7f), new Vector3(3.8f, 3f, 4.0f), seats.Concat(new[] { wp }));
            }

            // =========================================== the central display tables on a lavender rug
            {
                Rug(-2.1f, 2.1f, 3.3f, 7.3f);
                foreach (var (tdb, upper) in new[] { (3.8f, true), (5.8f, false) })
                {
                    float u0 = -1.6f, u1 = 1.6f, d0 = tdb, d1 = tdb + 1.0f;
                    B(wood, u0, u1, 0.78f, 0.86f, d0, d1, StWoodLt); B(wood, u0 - 0.04f, u1 + 0.04f, 0.86f, 0.9f, d0 - 0.04f, d1 + 0.04f, StWood);
                    B(wood, u0 + 0.05f, u1 - 0.05f, 0.22f, 0.27f, d0 + 0.05f, d1 - 0.05f, StWood);                    // the lower shelf
                    foreach (var (lu, ldb) in new[] { (u0 + 0.03f, d0 + 0.03f), (u1 - 0.2f, d0 + 0.03f), (u0 + 0.03f, d1 - 0.2f), (u1 - 0.2f, d1 - 0.2f) })
                    { B(wood, lu, lu + 0.17f, 0f, 0.78f, ldb, ldb + 0.17f, StTrim); B(wood, lu - 0.02f, lu + 0.19f, 0.5f, 0.56f, ldb - 0.02f, ldb + 0.19f, StTrim * 0.96f); }
                    // a runner with embroidered flowers
                    B(items, -0.5f, 0.5f, 0.9f, 0.905f, d0 + 0.12f, d1 - 0.12f, StCream); for (int k = 0; k < 4; k++) items.Sphere(P(-0.35f + k * 0.23f, 0.915f, (d0 + d1) / 2), 0.04f, pastel[(k * 2) % pastel.Length], 6);
                    // on the lower shelf: yarn baskets and a tin
                    foreach (var bu in new[] { -1.05f, 0.9f })
                    {
                        var bp = P(bu, 0.27f, (d0 + d1) / 2); items.Cyl(bp, 0.22f, 0.22f, H("#B98A4E"), 12, null, 0.25f);
                        for (int k = 0; k < 3; k++) items.Sphere(bp + new Vector3((k - 1) * 0.1f, 0.26f, 0), 0.1f, pastel[(k * 3 + (int)(bu * 3) + 8) % pastel.Length], 8);
                    }
                    B(items, -0.3f, 0.3f, 0.27f, 0.41f, d0 + 0.25f, d1 - 0.25f, StCream); B(items, -0.3f, 0.3f, 0.41f, 0.43f, d0 + 0.25f, d1 - 0.25f, pastel[1]);
                    if (upper)
                    {
                        CModel("cafe_hydrangea", parent, Wl(P(-1.1f, 0.9f, (d0 + d1) / 2)), Fc(Quaternion.identity), 1.0f, false);
                        // an embroidery hoop on a little stand, scissors in a cup, a basket with yarn, pattern cards
                        StHoop(items, P(0.0f, 1.15f, d0 + 0.65f), new Vector3(0, 0.35f, 0.94f).normalized, 0.24f, H("#EE8AA8"));
                        B(items, -0.04f, 0.04f, 0.9f, 1.0f, d0 + 0.62f, d0 + 0.7f, StWoodDk);
                        items.Cyl(P(0.75f, 0.9f, d0 + 0.3f), 0.06f, 0.14f, H("#B8BEC7"), 10); items.Box(P(0.75f, 1.08f, d0 + 0.3f), new Vector3(0.025f, 0.14f, 0.02f), StBrass, Quaternion.Euler(0, 0, 10));
                        var bp2 = P(1.2f, 0.9f, (d0 + d1) / 2); items.Cyl(bp2, 0.2f, 0.2f, H("#B98A4E"), 12, null, 0.24f);
                        for (int k = 0; k < 3; k++) items.Sphere(bp2 + new Vector3((k - 1) * 0.1f, 0.24f, 0), 0.1f, pastel[(k * 2 + 1) % pastel.Length], 8);
                        for (int k = 0; k < 3; k++) B(items, -0.65f + k * 0.1f, -0.4f + k * 0.1f, 0.905f + k * 0.02f, 0.915f + k * 0.02f, d0 + 0.2f - k * 0.02f, d0 + 0.5f - k * 0.02f, pastel[(k * 2 + 5) % pastel.Length]);
                    }
                    else
                    {
                        // glass jars of buttons, a red pin cushion, a stack of pattern cards, a little hoop
                        for (int k = 0; k < 3; k++) StJar(items, P(-1.2f + k * 0.3f, 0.9f, d0 + 0.3f), 0.1f, 0.3f, pastel[(k * 3 + 2) % pastel.Length]);
                        var pc = P(0.1f, 0.9f, (d0 + d1) / 2); items.Sphere(pc + Vector3.up * 0.1f, 0.15f, H("#D9534A"), 10, new Vector3(1f, 0.7f, 1f));
                        for (int k = 0; k < 7; k++) items.Box(pc + new Vector3(Mathf.Cos(k) * 0.08f, 0.2f, Mathf.Sin(k) * 0.08f), new Vector3(0.012f, 0.05f, 0.012f), H("#F4C542"));
                        for (int k = 0; k < 4; k++) B(items, 0.6f, 1.0f, 0.905f + k * 0.012f, 0.915f + k * 0.012f, d0 + 0.3f + k * 0.02f, d0 + 0.65f + k * 0.02f, pastel[(k * 3 + 1) % pastel.Length]);
                        StHoop(items, P(1.3f, 1.0f, d1 - 0.3f), new Vector3(0, 0.5f, 0.87f).normalized, 0.2f, H("#C9AEDD"));
                    }
                    SolidU(u0 - 0.04f, u1 + 0.04f, 0.92f, d0 - 0.04f, d1 + 0.04f, "Display table");
                }
                var dp = StPoint(parent, "display", "Display tables", "Browse", Wl(P(0, 1.0f, 5.3f)), 1.6f);
                BkPendant(parent, F, decor, glows, 0f, -hd + 5.3f, 0.95f, 0.4f, 0.9f);
                StZone(parent, "display", SidStitcheryZone.Kind.Display, F, P(0, 0, 5.3f), new Vector3(4.6f, 3f, 4.6f), new[] { dp });
            }

            // =========================================== the entrance: display platforms under the windows, a mat, plants, banners
            {
                Rug(-1.1f, 1.1f, 2 * hd - 0.95f, 2 * hd - 0.25f);
                foreach (var s in new[] { -1f, 1f })
                {
                    float u0 = s > 0 ? 1.9f : -5.7f, u1 = s > 0 ? 5.7f : -1.9f, cu = (u0 + u1) / 2;
                    B(wood, u0, u1, 0f, 0.95f, 2 * hd - 0.8f, 2 * hd - 0.1f, StSage); B(wood, u0 - 0.04f, u1 + 0.04f, 0.95f, 1.02f, 2 * hd - 0.84f, 2 * hd - 0.06f, StWoodLt);
                    for (int k = 0; k < 3; k++) { float pc2 = u0 + 0.25f + k * (u1 - u0 - 0.5f) / 2f; B(wood, pc2 - 0.45f, pc2 + 0.45f, 0.2f, 0.8f, 2 * hd - 0.84f, 2 * hd - 0.82f, StSageDk); }
                    Solid(P(cu, 0.5f, 2 * hd - 0.45f), new Vector3(u1 - u0, 1.0f, 0.7f), "Display platform");
                    var fl = 2 * hd - 0.45f;
                    if (s < 0)
                    {
                        // a mannequin with a pink scarf, a yarn basket, folded fabrics, a hydrangea pot
                        var mc = P(cu - 0.8f, 1.02f, fl); decor.Cyl(mc, 0.17f, 0.03f, H("#5A4636"), 12); decor.Cyl(mc + Vector3.up * 0.03f, 0.018f, 0.7f, H("#5A4636"), 8);
                        decor.Cyl(mc + Vector3.up * 0.72f, 0.14f, 0.48f, H("#F2E3CF"), 12, null, 0.11f); decor.Sphere(mc + Vector3.up * 1.26f, 0.07f, H("#F2E3CF"), 8);
                        decor.Box(mc + new Vector3(0, 1.08f, 0), new Vector3(0.3f, 0.07f, 0.26f), H("#F08CB5")); decor.Box(mc + new Vector3(0.12f, 0.9f, 0.1f), new Vector3(0.07f, 0.3f, 0.04f), H("#F08CB5"));
                        var bc2 = P(cu + 0.4f, 1.02f, fl); decor.Cyl(bc2, 0.22f, 0.28f, H("#B98A4E"), 12, null, 0.27f);
                        for (int k = 0; k < 4; k++) decor.Sphere(bc2 + new Vector3((k - 1.5f) * 0.09f, 0.32f, ((k % 2) * 2 - 1) * 0.05f), 0.11f, pastel[(k * 2 + 3) % pastel.Length], 8);
                        for (int k = 0; k < 4; k++) B(decor, cu + 1.0f, cu + 1.5f, 1.02f + k * 0.045f, 1.06f + k * 0.045f, fl - 0.18f, fl + 0.18f, pastel[(k * 3 + 1) % pastel.Length]);
                        CModel("cafe_hydrangea", parent, Wl(P(cu - 1.5f, 1.02f, fl)), Fc(Quaternion.identity), 0.8f, false);
                    }
                    else
                    {
                        // thread spools on little shelves, a big hoop, rolled fabrics, a hydrangea pot
                        foreach (var sy in new[] { 1.5f, 1.95f })
                        {
                            B(wood, cu - 1.4f, cu + 0.3f, sy, sy + 0.035f, 2 * hd - 0.6f, 2 * hd - 0.2f, StWoodLt);
                            for (int k = 0; k < 11; k++) items.Cyl(P(cu - 1.3f + k * 0.15f, sy + 0.035f, 2 * hd - 0.4f), 0.04f, 0.1f, StHue(k * 0.085f + sy * 0.2f), 8);
                        }
                        StHoop(decor, P(cu - 0.4f, 1.35f, 2 * hd - 0.3f), Vector3.back, 0.3f, H("#C9AEDD"));
                        for (int k = 0; k < 3; k++) decor.Cyl(P(cu + 1.0f + k * 0.13f, 1.02f, fl), 0.07f, 0.95f - k * 0.1f, pastel[(k * 3) % pastel.Length], 8);
                        CModel("cafe_hydrangea", parent, Wl(P(cu - 1.5f, 1.02f, fl)), Fc(Quaternion.identity), 0.8f, false);
                    }
                }
                foreach (var pu in new[] { -1.65f, 1.65f }) CModel("cafe_plant_tall", parent, Wl(P(pu, 0, 2 * hd - 0.5f)), Fc(Look(P(pu, 0, 2 * hd - 0.5f), P(0, 0, 6f))), 1f, true, 0.45f);
                // the two maroon banners hung under the front beam: a spool and a pair of scissors, facing the door's side of the room
                foreach (var s in new[] { -1f, 1f })
                {
                    var bp = P(s * 3.6f, 0, 2 * hd - 1.6f);
                    var BM = Matrix4x4.TRS(new Vector3(bp.x, 0, bp.z), Quaternion.identity, Vector3.one);
                    BoxM(decor, BM, new Vector3(0, 3.4f, 0), new Vector3(0.8f, 1.35f, 0.04f), StMaroon);
                    BoxM(decor, BM, new Vector3(0, 3.4f, 0.025f), new Vector3(0.7f, 1.25f, 0.01f), StMaroonLt * 0.9f);
                    BoxM(decor, BM, new Vector3(0, 4.12f, 0), new Vector3(0.9f, 0.05f, 0.07f), StBrass);
                    foreach (var bx in new[] { -0.3f, 0.3f }) BoxM(decor, BM, new Vector3(bx, 4.2f, 0), new Vector3(0.012f, 0.18f, 0.012f), StBrass);
                    if (s < 0) { var sp = BM.MultiplyPoint3x4(new Vector3(0, 3.28f, 0.04f)); decor.Cyl(sp - new Vector3(0, 0.15f, 0), 0.13f, 0.3f, H("#F08CB5"), 10, Quaternion.Euler(90, 0, 0), 0.13f); decor.Cyl(sp - new Vector3(0, 0.17f, 0.0f), 0.17f, 0.04f, StCream, 10, Quaternion.Euler(90, 0, 0)); }
                    else { var sp = BM.MultiplyPoint3x4(new Vector3(0, 3.35f, 0.04f)); foreach (var sg in new[] { -1f, 1f }) decor.Box(sp, new Vector3(0.05f, 0.55f, 0.02f), StBrass, Quaternion.Euler(0, 0, sg * 20)); decor.Cyl(sp - new Vector3(0.12f, 0.3f, 0), 0.06f, 0.02f, StBrass, 8, Quaternion.Euler(90, 0, 0)); decor.Cyl(sp - new Vector3(-0.12f, 0.3f, 0), 0.06f, 0.02f, StBrass, 8, Quaternion.Euler(90, 0, 0)); }
                }
                foreach (var x in new[] { -6.35f, 6.35f }) BkSconce(parent, F, new Vector3(x, 2.9f, hd), Vector3.back);
                BkPendant(parent, F, decor, glows, 0f, hd - 1.3f, 0.9f, 0.34f, 0.85f);
                CLight(parent, "Fill light", Wl(P(0, h - 0.6f, 4.2f)), new Color(1f, 0.87f, 0.7f), 9f, 0.5f);
                CLight(parent, "Fill light", Wl(P(0, h - 0.6f, 8.4f)), new Color(1f, 0.87f, 0.7f), 9f, 0.5f);
                StZone(parent, "entrance", SidStitcheryZone.Kind.Entrance, F, P(0, 0, 2 * hd - 0.9f), new Vector3(3.0f, 3f, 1.8f), Enumerable.Empty<SidInteractable>());
            }
            if (seats.Count > 0) CExtra(parent, "folk_6", seats[0], false);

            Emit(walls, "Stitchery walls", parent, F); Emit(wood, "Stitchery woodwork", parent, F); Emit(counter, "Stitchery counter", parent, F); Emit(rugs, "Stitchery rugs", parent, F);
            Emit(items, "Stitchery merchandise", parent, F); Emit(decor, "Stitchery decor", parent, F); Emit(glows, "Stitchery lamp glow", parent, F, bkGlow, false);
            StLog.Add("room: seats " + seats.Count + ", points " + string.Join(", ", parent.GetComponentsInChildren<SidInteractable>(true).Where(i => i.kind == SidKind.Stitchery && i.id != "seat").Select(i => i.id)) + ", lights " + parent.GetComponentsInChildren<Light>(true).Length);
        }
    }
}
