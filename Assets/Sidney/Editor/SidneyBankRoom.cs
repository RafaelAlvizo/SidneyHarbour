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
    /// <summary>The Sidney Harbour Bank's room, below the town: the approved floor plan, 14.4 m wide and 10.6 m deep.  Room space:
    /// origin at the floor's centre, +z towards the street and the door.  Plans are drawn in (u, db): u is the viewer's right
    /// as you walk in and face the back wall (x = -u), db the distance from the back wall (z = -hd + db).
    /// Back wall: the teller counter (three stations, glass screens, brass posts) under the arched bank sign between two wood
    /// doors; queue ropes in front of it; the private consultation room in the back-left corner.  Right wall: the ATM alcove
    /// (two machines), two chairs and a wood door.  Left wall: the customer service desk.  Middle: the waiting area (a blue rug,
    /// four cream armchairs round a table).  Front wall: the arched double door and two windows onto Beacon Avenue.</summary>
    public static partial class SidneyPolish
    {
        const float BkHW = 7.2f, BkHD = 5.3f, BkH = 4.2f;
        static readonly Color BkFloorA = H("#E6B67F"), BkFloorB = H("#DDA874"), BkRugBlue = H("#6F86AE"), BkRugBorder = H("#EBDDB8"), BkRugMotif = H("#8FA3C6");

        static Room BkRoom(Transform root, Vector3 above, float yaw, out Transform arrive, out Transform roomRoot)
        {
            roomRoot = new GameObject("Room").transform; roomRoot.SetParent(root); roomRoot.gameObject.AddComponent<SidRoom>();
            float hw = BkHW, hd = BkHD, h = BkH;
            var r = new Room { frame = Matrix4x4.TRS(new Vector3(above.x, BkRoomY, above.z), Quaternion.Euler(0, yaw, 0), Vector3.one), hw = hw, hd = hd, height = h, doorX = 0 };
            roomRoot.position = r.frame.GetColumn(3); roomRoot.rotation = r.frame.rotation;
            var F = r.frame; float t = 0.14f;
            Wall(roomRoot, F, new Vector3(0, -0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), "Floor");
            Wall(roomRoot, F, new Vector3(0, h + 0.06f, 0), new Vector3(hw * 2 + t * 2, 0.12f, hd * 2 + t * 2), "Ceiling");
            foreach (var sx in new[] { -1f, 1f }) Wall(roomRoot, F, new Vector3(sx * (hw + t / 2), h / 2, 0), new Vector3(t, h, hd * 2));
            foreach (var sz in new[] { -1f, 1f }) Wall(roomRoot, F, new Vector3(0, h / 2, sz * (hd + t / 2)), new Vector3(hw * 2 + t * 2, h, t));
            arrive = Spot(roomRoot, "Arrive", r.L(0, 0.05f, hd - 1.4f), r.Yaw(180));
            BkShell(roomRoot, r);
            BkFurnish(roomRoot, r);
            return r;
        }

        static void BkShell(Transform parent, Room r)
        {
            float hw = BkHW, hd = BkHD, h = BkH;
            var F = r.frame; var rot = F.rotation;
            var sh = new MB(); var lg = new MB();
            // ---- floor planks (light honey), walls, ceiling
            int np = 36; float pw = 2 * hw / np;
            for (int i = 0; i < np; i++) { var c = (i % 2 == 0 ? BkFloorA : BkFloorB) * (0.96f + 0.08f * (float)libRng.NextDouble()); LR(sh, -hw + i * pw + 0.004f, -hw + (i + 1) * pw - 0.004f, -0.04f, 0f, -hd, hd, c); }
            LR(sh, -hw - 0.1f, hw + 0.1f, 0, h, -hd - 0.1f, -hd, LPlaster); LR(sh, -hw - 0.1f, hw + 0.1f, 0, h, hd, hd + 0.1f, LPlaster);
            LR(sh, -hw - 0.1f, -hw, 0, h, -hd, hd, LPlaster); LR(sh, hw, hw + 0.1f, 0, h, -hd, hd, LPlaster);
            LR(sh, -hw - 0.1f, hw + 0.1f, h, h + 0.1f, -hd - 0.1f, hd + 0.1f, H("#F8EEDB"));
            // wainscot, baseboard, chair rail and crown all round
            void Ring(float y0, float y1, float d, Color c)
            {
                LR(sh, -hw, hw, y0, y1, -hd, -hd + d, c); LR(sh, -hw, hw, y0, y1, hd - d, hd, c);
                LR(sh, -hw, -hw + d, y0, y1, -hd, hd, c); LR(sh, hw - d, hw, y0, y1, -hd, hd, c);
            }
            Ring(0.1f, 0.95f, 0.03f, H("#F6E7C9")); Ring(0f, 0.1f, 0.05f, BkWoodDk); Ring(0.95f, 1.02f, 0.06f, H("#FBF2DC")); Ring(h - 0.2f, h, 0.1f, H("#FBF2DC"));
            // coffered ceiling: beams across the room and along it
            foreach (var db in new[] { 1.4f, 3.9f, 6.4f, 8.9f }) LR(sh, -hw, hw, h - 0.3f, h, -hd + db - 0.17f, -hd + db + 0.17f, BkWood);
            foreach (var u in new[] { -5.4f, -1.8f, 1.8f, 5.4f }) LR(sh, -u - 0.12f, -u + 0.12f, h - 0.2f, h - 0.3f, -hd, hd, BkWoodLt);
            // the front door seen from inside: navy frame, two glazed leaves with muntins, an arched transom
            {
                float dh = 1.1f, ds = 2.6f, dr = 0.9f, z0 = hd - 0.07f, z1 = hd - 0.02f;
                LR(sh, -dh - 0.12f, -dh, 0f, ds, z0, hd, BkNavyDk); LR(sh, dh, dh + 0.12f, 0f, ds, z0, hd, BkNavyDk); LR(sh, -dh - 0.12f, dh + 0.12f, ds, ds + 0.1f, z0, hd, BkNavyDk);
                foreach (var s in new[] { -1f, 1f })
                {
                    float x0 = s > 0 ? 0.02f : -dh, x1 = s > 0 ? dh : -0.02f, mid = (x0 + x1) / 2;
                    LR(sh, x0, x1, 0f, ds, z0 + 0.01f, z1, BkNavy);
                    LR(sh, x0 + 0.12f, x1 - 0.12f, 0.9f, 2.45f, z0, z0 + 0.012f, BkGlassCol);
                    LR(sh, x0 + 0.1f, x1 - 0.1f, 0.5f, 0.85f, z0, z0 + 0.012f, BkNavyDk);
                    LR(sh, mid - 0.018f, mid + 0.018f, 0.9f, 2.45f, z0 - 0.015f, z0 + 0.012f, BkNavyDk);
                    for (int k = 1; k < 3; k++) { float y = 0.9f + k * (2.45f - 0.9f) / 3f; LR(sh, x0 + 0.12f, x1 - 0.12f, y - 0.018f, y + 0.018f, z0 - 0.015f, z0 + 0.012f, BkNavyDk); }
                    float hp = s > 0 ? 0.12f : -0.12f; LR(sh, hp - 0.02f, hp + 0.02f, 0.95f, 1.5f, z0 - 0.07f, z0 - 0.01f, BkBrass);
                }
                int ntr = 7; float htr = dr / ntr;
                for (int i = 0; i < ntr; i++) { float ym = (i + 0.5f) * htr, hh = (dh - 0.03f) * Mathf.Sqrt(Mathf.Max(0.0001f, 1f - (ym / dr) * (ym / dr))); LR(sh, -hh, hh, ds + 0.1f + i * htr, ds + 0.1f + (i + 1) * htr * 1.02f, z0, z0 + 0.012f, BkGlassCol); }
            }
            Emit(sh, "Bank shell", parent, F); Emit(lg, "Bank ceiling glow", parent, F, glow, false);

            // ---- the two front windows (the street seen through them): frames and arch corners on the wall, a painted view card
            var wm = new MB();
            foreach (var x in new[] { -4.7f, 4.7f })
                LRoomWindow(parent, r, wm, Matrix4x4.TRS(new Vector3(x, 0, hd), Quaternion.Euler(0, 180, 0), Vector3.one), 1.4f, 0.9f, 2.5f, 0.85f, cafeDay, "front");
            Emit(wm, "Bank window frames", parent, F);
        }

        // ------------------------------------------------------------------ plan helpers (box in u/db space, painting, sconce, lamp, text)
        static void BkBox(MB mb, float hd, float u0, float u1, float y0, float y1, float db0, float db1, Color c) => LR(mb, -u1, -u0, y0, y1, -hd + db0, -hd + db1, c);

        /// <summary>A framed landscape (sky, sea, hills) hung on a wall: <paramref name="centre"/> is the middle of the picture, <paramref name="normal"/> the way it faces (into the room).</summary>
        static void BkPainting(MB mb, Vector3 centre, Vector3 normal, float w, float h, int variant = 0)
        {
            var M = Matrix4x4.TRS(centre, Quaternion.LookRotation(normal), Vector3.one);
            BoxM(mb, M, new Vector3(0, 0, 0.03f), new Vector3(w, h, 0.06f), BkWood);
            BoxM(mb, M, new Vector3(0, 0, 0.065f), new Vector3(w - 0.12f, h - 0.12f, 0.02f), H("#F5EBD2"));
            float iw = w - 0.3f, ih = h - 0.3f;
            BoxM(mb, M, new Vector3(0, 0, 0.08f), new Vector3(iw, ih, 0.01f), H(variant == 1 ? "#A9C8E8" : "#9CCBEF"));
            BoxM(mb, M, new Vector3(0, -ih * 0.25f, 0.09f), new Vector3(iw, ih * 0.45f, 0.01f), H("#5FB0D6"));
            BoxM(mb, M, new Vector3(-iw * 0.2f, -ih * 0.05f, 0.095f), new Vector3(iw * 0.6f, ih * 0.22f, 0.01f), H("#79AE6E"));
            BoxM(mb, M, new Vector3(iw * 0.25f, -ih * 0.02f, 0.1f), new Vector3(iw * 0.3f, ih * 0.16f, 0.01f), H("#5E9560"));
            BoxM(mb, M, new Vector3(iw * 0.05f, -ih * 0.3f, 0.105f), new Vector3(0.18f, 0.2f, 0.01f), H("#F8F4EC"));
        }

        static void BkSconce(Transform parent, Matrix4x4 F, Vector3 at, Vector3 normal)
        {
            var rot = F.rotation;
            CModel("cafe_sconce", parent, F.MultiplyPoint3x4(at), rot * Quaternion.LookRotation(normal), 1f, false);
            Card(parent, "Sconce glow", F.MultiplyPoint3x4(at + Vector3.up * 0.17f) + rot * normal * 0.015f, rot * normal, rot * Vector3.up, 1.0f, 1.0f, cafeHalo);
        }

        /// <summary>A pendant lamp: a brass cap and chain from the ceiling, a frosted bowl glowing under it, and a light.</summary>
        static void BkPendant(Transform parent, Matrix4x4 F, MB decor, MB glows, float x, float z, float drop, float r, float intensity)
        {
            float top = BkH - 0.3f, y = top - drop;
            decor.Cyl(new Vector3(x, top, z), 0.1f, 0.07f, BkBrass, 10);
            decor.Cyl(new Vector3(x, y + 0.32f, z), 0.012f, top - y - 0.3f, BkBrass, 6);
            decor.Cyl(new Vector3(x, y + 0.3f, z), 0.07f, 0.07f, BkBrass, 10);
            glows.Cyl(new Vector3(x, y, z), r, 0.3f, Color.white, 18, null, r * 0.45f);
            decor.Cyl(new Vector3(x, y - 0.02f, z), r * 0.98f, 0.03f, BkBrass, 18);
            CLight(parent, "Pendant light", F.MultiplyPoint3x4(new Vector3(x, y - 0.5f, z)), new Color(1f, 0.82f, 0.56f), 7.5f, intensity);
        }

        static void BkText(Transform parent, Matrix4x4 F, string text, Vector3 at, Vector3 normal, float h, Color ink)
        {
            if (!signFont) return;
            var tg = new GameObject("Text " + text); tg.transform.SetParent(parent, false);
            tg.transform.position = F.MultiplyPoint3x4(at) + F.rotation * normal * 0.004f; tg.transform.rotation = F.rotation * Quaternion.LookRotation(-normal);
            var tm = tg.AddComponent<TextMesh>(); tm.text = text; tm.font = signFont; tm.fontSize = 96; tm.characterSize = h / 9.6f;
            tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center; tm.color = ink;
            var mr = tg.GetComponent<MeshRenderer>(); mr.sharedMaterial = signFont.material; mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        /// <summary>A navy plate with a gold rim on a wall (<paramref name="normal"/> out of the wall), for the room signs.</summary>
        static void BkPlate(MB mb, Vector3 centre, Vector3 normal, float w, float h)
        {
            var M = Matrix4x4.TRS(centre, Quaternion.LookRotation(normal), Vector3.one);
            BoxM(mb, M, new Vector3(0, 0, 0.02f), new Vector3(w + 0.1f, h + 0.1f, 0.04f), BkGold);
            BoxM(mb, M, new Vector3(0, 0, 0.045f), new Vector3(w, h, 0.02f), BkNavy);
        }

        static void BkFurnish(Transform parent, Room r)
        {
            float hw = BkHW, hd = BkHD, h = BkH;
            var F = r.frame; var rot = F.rotation;
            Vector3 P(float u, float y, float db) => new Vector3(-u, y, -hd + db);               // plan to room space
            Vector3 Wl(Vector3 l) => F.MultiplyPoint3x4(l);
            Quaternion Look(Vector3 from, Vector3 to) { var d = to - from; d.y = 0; return Quaternion.LookRotation(d.normalized); }
            Quaternion Fc(Quaternion local) => rot * local;
            float armTop = FurnF("cafe_armchair", "seat_top", 0.47f), chairTop = FurnF("cafe_chair", "seat_top", 0.5f), tableTop = FurnF("cafe_table_round", "top", 0.745f), coffeeTop = FurnF("cafe_coffee_table", "top", 0.45f);
            float armSit = FurnSits("cafe_armchair")[0].y, chairSit = FurnSits("cafe_chair")[0].y;
            var screens = new MB(); var walls = new MB(); var wood = new MB(); var rugs = new MB(); var decor = new MB(); var glows = new MB(); var counter = new MB();
            var waitSeats = new List<SidInteractable>(); var atmSeats = new List<SidInteractable>(); var consultSeats = new List<SidInteractable>();
            var tellerPts = new List<SidInteractable>(); var atmPts = new List<SidInteractable>();
            void Solid(Vector3 centre, Vector3 size, string name) => Wall(parent, F, centre, size, name);
            void SolidU(float u0, float u1, float y1, float db0, float db1, string name) => Solid(P((u0 + u1) / 2, y1 / 2, (db0 + db1) / 2), new Vector3(u1 - u0, y1, db1 - db0), name);
            GameObject Armchair(Vector3 at, Vector3 faceTo, Material uph, List<SidInteractable> seats)
            {
                var q = Fc(Look(at, faceTo));
                var ac = CModel("cafe_armchair", parent, Wl(at), q, 1f, true, 0.85f, 0.6f);
                if (ac) { ac.name = "Armchair"; BkTint(ac, uph); }
                seats.Add(BkSeat(parent, Wl(at) + q * new Vector3(0, 0, armSit), q, "Armchair", armTop, 0.9f));
                // a cushion on the seat's back
                var lq = Look(at, faceTo);
                decor.Box(at + lq * new Vector3(0, 0.62f, -0.2f), new Vector3(0.3f, 0.28f, 0.09f), BkRugBlue, lq * Quaternion.Euler(-12, 0, 6));
                return ac;
            }

            // =========================================== the back wall: the arched bank sign between two wood doors
            {
                float uc = 1.6f;                                                               // the counter's centre
                const float pw = 2.0f, py0 = 1.95f, py1 = 3.0f, pry = 0.75f;
                BkBox(walls, hd, uc - pw, uc + pw, py0, py1, 0f, 0.06f, BkNavy);
                LDisc(walls, -uc, py1, pw, pry, -hd, -hd + 0.06f, BkNavy, 12);
                BkBox(walls, hd, uc - pw - 0.14f, uc - pw, py0, py1, 0f, 0.1f, BkTrim); BkBox(walls, hd, uc + pw, uc + pw + 0.14f, py0, py1, 0f, 0.1f, BkTrim);
                LDisc(walls, -uc, py1, pw + 0.14f, pry + 0.14f, -hd, -hd + 0.04f, BkTrim, 12); LDisc(walls, -uc, py1, pw, pry, -hd + 0.04f, -hd + 0.07f, BkNavy, 12);
                // gold laurel sprigs either side of the lettering: a slightly bowed stem with pairs of leaves, tips pointing up
                foreach (var s in new[] { -1f, 1f })
                {
                    float su = uc + s * 1.62f;
                    decor.Box(P(su, 2.58f, 0.085f), new Vector3(0.035f, 0.9f, 0.02f), BkGold, Quaternion.Euler(0, 0, -s * 7));
                    for (int k = 0; k < 5; k++)
                    {
                        float y = 2.2f + k * 0.17f, off = -s * 0.04f * (k - 2) * 0.35f;
                        foreach (var side in new[] { -1f, 1f })
                            decor.Box(P(su + off + side * 0.11f, y + 0.05f, 0.085f), new Vector3(0.2f, 0.065f, 0.02f), BkGold, Quaternion.Euler(0, 0, side * 38f));
                    }
                }
                BkText(parent, F, "SIDNEY HARBOUR", P(uc, 2.72f, 0.09f), Vector3.forward, 0.27f, BkGold);
                BkText(parent, F, "BANK", P(uc, 2.3f, 0.09f), Vector3.forward, 0.5f, H("#F3C95A"));
                foreach (var du in new[] { -3.0f, 3.0f })                                       // the two wood doors, well clear of the sign
                {
                    float d0 = uc + du;
                    BkBox(wood, hd, d0 - 0.55f, d0 + 0.55f, 0f, 2.35f, 0f, 0.06f, BkWood);
                    BkBox(wood, hd, d0 - 0.45f, d0 - 0.05f, 0.25f, 2.2f, 0.06f, 0.09f, BkWoodLt); BkBox(wood, hd, d0 + 0.05f, d0 + 0.45f, 0.25f, 2.2f, 0.06f, 0.09f, BkWoodLt);
                    BkBox(wood, hd, d0 - 0.62f, d0 - 0.55f, 0f, 2.42f, 0f, 0.1f, BkWoodDk); BkBox(wood, hd, d0 + 0.55f, d0 + 0.62f, 0f, 2.42f, 0f, 0.1f, BkWoodDk); BkBox(wood, hd, d0 - 0.62f, d0 + 0.62f, 2.35f, 2.42f, 0f, 0.1f, BkWoodDk);
                    BkBox(wood, hd, d0 + (du < 0 ? 0.35f : -0.35f) - 0.02f, d0 + (du < 0 ? 0.35f : -0.35f) + 0.02f, 1.0f, 1.2f, 0.09f, 0.15f, BkBrass);
                    BkSconce(parent, F, P(d0, 2.85f, 0f), Vector3.forward);
                }
            }

            // =========================================== the teller counter: three stations, glass screens, brass posts, monitors
            {
                float u0 = -2.0f, u1 = 5.2f, dbA = 2.0f, dbB = 3.4f;
                BkBox(counter, hd, u0, u1, 0.1f, 1.0f, dbA, dbB, BkWood);
                BkBox(counter, hd, u0 - 0.05f, u1 + 0.05f, 0f, 0.1f, dbA - 0.05f, dbB + 0.05f, BkWoodDk);
                BkBox(counter, hd, u0 - 0.1f, u1 + 0.1f, 1.0f, 1.07f, dbA - 0.1f, dbB + 0.15f, BkMarble);
                float[] posts = { -2.0f, 0.4f, 2.8f, 5.2f };
                foreach (var pu in posts)
                {
                    BkBox(counter, hd, pu - 0.16f, pu + 0.16f, 0.1f, 1.0f, dbB - 0.05f, dbB + 0.08f, BkWoodLt);       // pilasters on the customer side
                    BkBox(counter, hd, pu - 0.16f, pu + 0.16f, 0.9f, 1.0f, dbB - 0.05f, dbB + 0.1f, BkWoodDk);
                    var pp = P(pu, 1.07f, dbB - 0.05f);
                    counter.Cyl(pp, 0.045f, 0.06f, BkBrass, 10); counter.Cyl(pp + Vector3.up * 0.06f, 0.026f, 0.8f, BkBrass, 10); counter.Sphere(pp + Vector3.up * 0.92f, 0.065f, BkBrass, 10);
                }
                for (int s = 0; s < 3; s++)
                {
                    float c0 = posts[s], c1 = posts[s + 1], cu = (c0 + c1) / 2;
                    BkBox(counter, hd, c0 + 0.2f, c1 - 0.2f, 0.25f, 0.85f, dbB, dbB + 0.03f, BkWoodLt);                 // two raised panels per bay
                    BkBox(counter, hd, c0 + 0.28f, c1 - 0.28f, 0.33f, 0.77f, dbB + 0.03f, dbB + 0.05f, BkWood);
                    // glass screen on the counter, a monitor behind it facing the teller, a card holder, a flower pot between bays
                    var gcen = Wl(P(cu, 1.07f + 0.38f, dbB - 0.05f));
                    var gc = Card(parent, "Teller glass", gcen, rot * Vector3.forward, Vector3.up, (c1 - c0) - 0.3f, 0.76f, bkGlassMat); gc.shadowCastingMode = ShadowCastingMode.Off;
                    BkBox(counter, hd, cu - 0.26f, cu + 0.26f, 1.2f, 1.52f, dbA + 0.55f, dbA + 0.6f, H("#2E3138"));
                    BkBox(counter, hd, cu - 0.23f, cu + 0.23f, 1.23f, 1.49f, dbA + 0.5f, dbA + 0.55f, H("#8EC1D8"));
                    BkBox(counter, hd, cu - 0.04f, cu + 0.04f, 1.07f, 1.2f, dbA + 0.57f, dbA + 0.62f, H("#2E3138"));
                    BkBox(counter, hd, cu - 0.14f, cu + 0.14f, 1.07f, 1.15f, dbA + 0.75f, dbA + 0.78f, H("#2E3138"));
                    BkBox(counter, hd, cu + 0.6f, cu + 0.78f, 1.07f, 1.2f, dbB - 0.3f, dbB - 0.15f, H("#7FB5A6"));
                    BkBox(counter, hd, cu - 0.82f, cu - 0.64f, 1.07f, 1.2f, dbB - 0.3f, dbB - 0.15f, H("#C9AEDD"));
                    // the teller's chair behind the counter
                    var sc = CModel("cafe_chair", parent, Wl(P(cu, 0, dbA - 0.55f)), Fc(Quaternion.LookRotation(Vector3.forward)), 1f, true, 0.7f, 0.55f);
                    if (sc) { sc.name = "Teller's chair"; BkTint(sc, bkUphNavy); }
                    tellerPts.Add(BkPoint(parent, "teller", "Teller " + (s + 1), "Speak", Wl(P(cu, 1.0f, dbB + 0.55f)), 1.5f));
                }
                CModel("cafe_hydrangea", parent, Wl(P(0.4f, 1.07f, dbB - 0.3f)), Fc(Quaternion.identity), 0.45f, false);
                CModel("cafe_hydrangea", parent, Wl(P(2.8f, 1.07f, dbB - 0.3f)), Fc(Quaternion.identity), 0.45f, false);
                SolidU(u0 - 0.1f, u1 + 0.1f, 1.1f, dbA - 0.1f, dbB + 0.15f, "Teller counter");
                // a pendant over each station, the queue ropes in front
                foreach (var cu in new[] { 0.4f - 1.2f, 1.6f, 4.0f }) BkPendant(parent, F, decor, glows, -cu, -hd + 2.7f, 1.0f, 0.3f, 0.7f);
                float[] qp = { -1.05f, 0.85f, 2.75f }; float qdb = 4.8f;
                foreach (var pu in qp)
                {
                    var pp = P(pu, 0, qdb);
                    decor.Cyl(pp, 0.16f, 0.035f, BkBrass, 14); decor.Cyl(pp + Vector3.up * 0.035f, 0.03f, 0.95f, BkBrass, 10); decor.Sphere(pp + Vector3.up * 1.03f, 0.07f, BkBrass, 10);
                    Solid(pp + Vector3.up * 0.5f, new Vector3(0.3f, 1f, 0.3f), "Stanchion");
                }
                for (int k = 0; k < 2; k++)
                {
                    var a = P(qp[k], 0.95f, qdb); var b2 = P(qp[k + 1], 0.95f, qdb); int seg = 8;
                    for (int i = 0; i < seg; i++)
                    {
                        float t0 = i / (float)seg, t1 = (i + 1) / (float)seg;
                        Vector3 p0 = Vector3.Lerp(a, b2, t0) - Vector3.up * (0.14f * Mathf.Sin(Mathf.PI * t0)), p1 = Vector3.Lerp(a, b2, t1) - Vector3.up * (0.14f * Mathf.Sin(Mathf.PI * t1));
                        var d = p1 - p0; decor.Box((p0 + p1) / 2, new Vector3(0.045f, 0.045f, d.magnitude + 0.01f), BkNavy, Quaternion.LookRotation(d));
                    }
                }
                // plants at either end of the counter
                foreach (var (pu, pdb) in new[] { (-2.65f, 0.9f), (-2.55f, 1.7f), (6.0f, 0.9f), (6.7f, 1.8f) })
                    CModel("cafe_plant_tall", parent, Wl(P(pu, 0, pdb)), Fc(Look(P(pu, 0, pdb), P(1.6f, 0, 6f))), 1f, true, 0.45f);
            }
            BkPainting(decor, P(6.3f, 1.9f, 0.08f), Vector3.forward, 1.0f, 0.75f);
            BkSconce(parent, F, P(5.4f, 2.4f, 0f), Vector3.forward);

            // =========================================== the private consultation room (back-left corner)
            {
                float uE = -3.2f, uW = -hw, dbS = 4.0f, t = 0.2f;
                // the walls: east partition, south wall with a doorway at u -4.4 .. -3.2 and a header over it
                BkBox(walls, hd, uE - t / 2, uE + t / 2, 0f, h, 0f, dbS, LPlaster);
                BkBox(walls, hd, uW, -4.4f, 0f, h, dbS - t / 2, dbS + t / 2, LPlaster);
                BkBox(walls, hd, -4.4f, uE + t / 2, 2.4f, h, dbS - t / 2, dbS + t / 2, LPlaster);
                // baseboards both faces
                BkBox(walls, hd, uE + t / 2, uE + t / 2 + 0.03f, 0f, 0.1f, 0f, dbS, BkWoodDk); BkBox(walls, hd, uE - t / 2 - 0.03f, uE - t / 2, 0f, 0.1f, 0f, dbS, BkWoodDk);
                BkBox(walls, hd, uW, -4.4f, 0f, 0.1f, dbS + t / 2, dbS + t / 2 + 0.03f, BkWoodDk);
                SolidU(uE - t / 2, uE + t / 2, h, 0f, dbS, "Consultation wall"); SolidU(uW, -4.4f, h, dbS - t / 2, dbS + t / 2, "Consultation wall");
                // the wood door frame and the two leaves standing open into the room
                BkBox(wood, hd, -4.52f, -4.4f, 0f, 2.45f, dbS - 0.14f, dbS + 0.14f, BkWoodDk);
                BkBox(wood, hd, -4.52f, uE - t / 2, 2.4f, 2.5f, dbS - 0.14f, dbS + 0.14f, BkWoodDk);
                BkBox(wood, hd, -4.38f, -4.33f, 0f, 2.35f, dbS - 0.6f, dbS - 0.05f, BkWood); BkBox(wood, hd, uE - t / 2 - 0.05f, uE - t / 2, 0f, 2.35f, dbS - 0.6f, dbS - 0.05f, BkWood);
                for (int k = 0; k < 2; k++) { float uu = k == 0 ? -4.36f : uE - t / 2 - 0.05f; BkBox(wood, hd, uu - 0.025f, uu + 0.025f, 1.0f, 1.8f, dbS - 0.55f, dbS - 0.1f, BkWoodLt); }
                // the sign over the doorway (on the hall side of the wall) and a light over the door
                var plateAt = P(-3.8f, 2.9f, dbS + t / 2 + 0.01f);
                BkPlate(decor, plateAt, Vector3.forward, 1.9f, 0.55f);
                BkText(parent, F, "Private", plateAt + new Vector3(0, 0.12f, 0) + new Vector3(0, 0, 0.07f), Vector3.forward, 0.2f, H("#F3E7CE"));
                BkText(parent, F, "Consultation", plateAt + new Vector3(0, -0.1f, 0) + new Vector3(0, 0, 0.07f), Vector3.forward, 0.22f, H("#F3E7CE"));
                // inside: the rug, the round table with four blue chairs, the bookcase, a plant, a painting, sconces
                BkBox(rugs, hd, -6.4f, -3.7f, 0.003f, 0.013f, 1.1f, 3.8f, BkRugBorder); BkBox(rugs, hd, -6.28f, -3.82f, 0.013f, 0.02f, 1.22f, 3.68f, BkRugBlue);
                var tc = P(-5.05f, 0, 2.45f);
                CModel("cafe_table_round", parent, Wl(tc), Fc(Quaternion.identity), 1f, true, 0.8f);
                CModel("cafe_hydrangea", parent, Wl(tc + Vector3.up * tableTop), Fc(Quaternion.identity), 0.8f, false);
                decor.Box(tc + new Vector3(0.18f, tableTop + 0.02f, 0.2f), new Vector3(0.28f, 0.04f, 0.2f), H("#9DB6DB"), Quaternion.Euler(0, 20, 0));
                decor.Box(tc + new Vector3(-0.2f, tableTop + 0.02f, -0.18f), new Vector3(0.28f, 0.04f, 0.2f), H("#F4D589"), Quaternion.Euler(0, -25, 0));
                foreach (var (dx, dz) in new[] { (-0.85f, 0f), (0.85f, 0f), (0f, -0.85f), (0f, 0.85f) })
                {
                    var at = tc + new Vector3(dx, 0, dz); var q = Fc(Look(at, tc));
                    var ch = CModel("cafe_chair", parent, Wl(at), q, 1f, true, 0.75f, 0.55f); if (ch) { ch.name = "Consultation chair"; BkTint(ch, bkUphBlue); }
                    consultSeats.Add(BkSeat(parent, Wl(at) + q * new Vector3(0, 0, chairSit), q, "Chair", chairTop, 0.85f));
                }
                var bcM = Matrix4x4.TRS(new Vector3(5.05f, 0, -hd + 0.25f), Quaternion.identity, Vector3.one);
                LBookcase(wood, bcM, 2.0f, 2.2f, 0.45f, 4);
                Solid(P(-5.05f, 1.1f, 0.25f), new Vector3(2.0f, 2.2f, 0.45f), "Consultation bookcase");
                decor.Sphere(P(-4.65f, 1.52f, 0.25f) + new Vector3(0, 0.12f, 0), 0.12f, H("#D9B77C"), 10); decor.Cyl(P(-4.65f, 1.4f, 0.25f), 0.05f, 0.1f, BkBrass, 8);
                CModel("cafe_plant_small", parent, Wl(P(-5.7f, 1.45f, 0.2f)), Fc(Quaternion.identity), 0.7f, false);
                CModel("cafe_plant_tall", parent, Wl(P(-6.8f, 0, 3.3f)), Fc(Look(P(-6.8f, 0, 3.3f), tc)), 1f, true, 0.45f);
                BkPainting(decor, new Vector3(hw - 0.06f, 1.9f, -hd + 2.45f), Vector3.left, 1.1f, 0.8f, 1);
                BkSconce(parent, F, new Vector3(hw - 0.0f, 2.3f, -hd + 1.3f), Vector3.left); BkSconce(parent, F, new Vector3(hw - 0.0f, 2.3f, -hd + 3.6f), Vector3.left);
                BkPendant(parent, F, decor, glows, 5.0f, -hd + 2.45f, 0.75f, 0.42f, 0.8f);
                var cp = BkPoint(parent, "consult", "Private consultation", "Look", Wl(P(-5.05f, 1.0f, 2.45f)), 2.0f);
                BkZone(parent, "consultation", SidBankZone.Kind.Consultation, F, P(-5.2f, 0, 2.0f), new Vector3(4.0f, 3f, 4.0f), consultSeats.Concat(new[] { cp }));
            }

            // =========================================== the waiting area: a blue rug, a round table and four cream armchairs
            {
                float cu = 0.25f, cdb = 7.3f;
                BkBox(rugs, hd, cu - 2.25f, cu + 2.25f, 0.003f, 0.013f, cdb - 1.45f, cdb + 1.45f, BkRugBorder);
                BkBox(rugs, hd, cu - 2.1f, cu + 2.1f, 0.013f, 0.02f, cdb - 1.3f, cdb + 1.3f, BkRugBlue);
                BkBox(rugs, hd, cu - 1.95f, cu + 1.95f, 0.02f, 0.024f, cdb - 1.15f, cdb - 1.1f, BkRugBorder); BkBox(rugs, hd, cu - 1.95f, cu + 1.95f, 0.02f, 0.024f, cdb + 1.1f, cdb + 1.15f, BkRugBorder);
                for (int k = 0; k < 5; k++) decor.Box(P(cu - 1.5f + k * 0.75f, 0.03f, cdb + 0.98f), new Vector3(0.16f, 0.006f, 0.16f), BkRugMotif, Quaternion.Euler(0, 45, 0));
                for (int k = 0; k < 5; k++) decor.Box(P(cu - 1.5f + k * 0.75f, 0.03f, cdb - 0.98f), new Vector3(0.16f, 0.006f, 0.16f), BkRugMotif, Quaternion.Euler(0, 45, 0));
                var tc = P(cu, 0, cdb);
                CModel("cafe_coffee_table", parent, Wl(tc), Fc(Quaternion.identity), 1f, true, 0.8f);
                CModel("cafe_hydrangea", parent, Wl(tc + Vector3.up * coffeeTop), Fc(Quaternion.identity), 0.8f, false);
                foreach (var (du, ddb) in new[] { (-1.25f, -0.7f), (1.25f, -0.7f), (-1.25f, 0.7f), (1.25f, 0.7f) })
                    Armchair(P(cu + du, 0, cdb + ddb), tc, bkUph, waitSeats);
            }

            // =========================================== the customer service desk (left wall): an L-shaped desk, a chair, a monitor, a sideboard
            {
                float uA = -5.45f, uB = -4.15f, dbA = 5.9f, dbMid = 7.6f, dbB = 8.95f, uC = -6.0f;
                BkBox(counter, hd, uA, uB, 0.1f, 1.0f, dbA, dbMid, BkWood); BkBox(counter, hd, uC, uB, 0.1f, 1.0f, dbMid, dbB, BkWood);
                BkBox(counter, hd, uA - 0.05f, uB + 0.05f, 0f, 0.1f, dbA - 0.05f, dbMid, BkWoodDk); BkBox(counter, hd, uC - 0.05f, uB + 0.05f, 0f, 0.1f, dbMid, dbB + 0.05f, BkWoodDk);
                BkBox(counter, hd, uA - 0.08f, uB + 0.1f, 1.0f, 1.06f, dbA - 0.08f, dbMid, H("#B97A3E")); BkBox(counter, hd, uC - 0.08f, uB + 0.1f, 1.0f, 1.06f, dbMid - 0.01f, dbB + 0.08f, H("#B97A3E"));
                BkBox(counter, hd, uB, uB + 0.03f, 0.25f, 0.85f, dbA + 0.1f, dbMid - 0.1f, BkWoodLt); BkBox(counter, hd, uB, uB + 0.03f, 0.25f, 0.85f, dbMid + 0.1f, dbB - 0.1f, BkWoodLt);
                SolidU(uA - 0.08f, uB + 0.1f, 1.1f, dbA - 0.08f, dbMid, "Service desk"); SolidU(uC - 0.08f, uB + 0.1f, 1.1f, dbMid, dbB + 0.08f, "Service desk");
                // the plate on the customers' side, the monitor (facing the chair), a pen cup, a card holder, a vase of hydrangeas
                var plateAt = P(uB - 0.25f, 1.2f, 6.9f);
                counter.Box(plateAt, new Vector3(0.025f, 0.24f, 0.62f), BkGold); counter.Box(plateAt + new Vector3(-0.013f, 0, 0), new Vector3(0.012f, 0.2f, 0.56f), H("#F7EAD0"));
                BkText(parent, F, "Customer", plateAt + new Vector3(-0.02f, 0.045f, 0), Vector3.left, 0.075f, H("#3A2A1A"));
                BkText(parent, F, "Service", plateAt + new Vector3(-0.02f, -0.05f, 0), Vector3.left, 0.075f, H("#3A2A1A"));
                BkBox(counter, hd, uA + 0.2f, uA + 0.27f, 1.2f, 1.52f, dbA + 0.35f, dbA + 0.85f, H("#2E3138"));
                BkBox(counter, hd, uA + 0.15f, uA + 0.2f, 1.23f, 1.49f, dbA + 0.38f, dbA + 0.82f, H("#8EC1D8"));
                BkBox(counter, hd, uA + 0.2f, uA + 0.3f, 1.06f, 1.2f, dbA + 0.55f, dbA + 0.65f, H("#2E3138"));
                counter.Cyl(P(uB - 0.2f, 1.06f, dbA + 0.25f), 0.04f, 0.12f, H("#B8BEC7"), 10);
                BkBox(counter, hd, uB - 0.35f, uB - 0.18f, 1.06f, 1.16f, dbA + 0.5f, dbA + 0.7f, BkGold);
                CModel("cafe_hydrangea", parent, Wl(P(uC + 0.55f, 1.06f, 8.3f)), Fc(Quaternion.identity), 0.7f, false);
                // the desk chair, in the notch behind the desk, facing the monitor
                var chAt = P(-5.72f, 0, 6.7f); var chQ = Fc(Look(chAt, P(uA, 0, 6.7f)));
                var chair = CModel("cafe_chair", parent, Wl(chAt), chQ, 1f, true, 0.7f, 0.55f); if (chair) { chair.name = "Customer service chair"; BkTint(chair, bkUphNavy); }
                // the sideboard along the wall with books and a plant, a painting over it, sconces
                BkBox(wood, hd, -hw, -hw + 0.5f, 0f, 0.95f, 6.1f, 8.6f, BkWood); BkBox(wood, hd, -hw, -hw + 0.52f, 0.95f, 1.0f, 6.05f, 8.65f, BkWoodLt);
                for (int k = 0; k < 6; k++) decor.Box(P(-hw + 0.2f, 1.0f + 0.14f, 6.2f + k * 0.045f), new Vector3(0.2f, 0.26f - (k % 3) * 0.03f, 0.04f), H(LSpines[(k * 2 + 1) % LSpines.Length]));
                CModel("cafe_plant_small", parent, Wl(P(-hw + 0.3f, 1.0f, 7.7f)), Fc(Quaternion.identity), 0.8f, false);
                Solid(P(-hw + 0.25f, 0.5f, 7.35f), new Vector3(0.5f, 1.0f, 2.5f), "Sideboard");
                BkPainting(decor, new Vector3(hw - 0.06f, 1.95f, -hd + 7.4f), Vector3.left, 1.8f, 1.05f);
                BkSconce(parent, F, new Vector3(hw - 0.0f, 2.35f, -hd + 6.2f), Vector3.left); BkSconce(parent, F, new Vector3(hw - 0.0f, 2.35f, -hd + 8.6f), Vector3.left);
                foreach (var pdb in new[] { 5.3f, 9.4f }) CModel("cafe_plant_tall", parent, Wl(P(-6.7f, 0, pdb)), Fc(Look(P(-6.7f, 0, pdb), P(0, 0, 7.5f))), 1f, true, 0.45f);
                BkPendant(parent, F, decor, glows, 5.6f, -hd + 7.45f, 0.8f, 0.4f, 0.8f);
                var sp = BkPoint(parent, "service", "Customer service", "Speak", Wl(P(-3.5f, 1.0f, 6.9f)), 1.6f);
                BkZone(parent, "service", SidBankZone.Kind.Service, F, P(-4.8f, 0, 7.4f), new Vector3(3.6f, 3f, 4.0f), new[] { sp });
            }

            // =========================================== the ATM alcove (right wall): two machines under an arched frame and a sign, two chairs, a door
            {
                float uW = hw, ux = uW - 0.5f; var atmCentres = new[] { 7.1f, 8.65f };
                // the arch frame on the wall (a stepped half-ellipse trim over a recessed panel), the sign and sconces
                float a0 = 6.3f, a1 = 9.45f, ac = (a0 + a1) / 2;
                BkBox(walls, hd, uW - 0.05f, uW, 0.1f, 2.65f, a0, a1, H("#EBD2A6"));
                {
                    // arch top: stepped strips of trim and panel, in the wall's own axes (x along the wall = db)
                    for (int i = 0; i < 8; i++)
                    {
                        float ym = (i + 0.5f) * 0.65f / 8f, k = 1f - (ym / 0.65f) * (ym / 0.65f), hwid = (a1 - a0) / 2 * Mathf.Sqrt(Mathf.Max(0.0001f, k));
                        walls.Box(P(uW - 0.03f, 2.65f + (i + 0.5f) * 0.65f / 8f, ac), new Vector3(0.06f, 0.65f / 8f * 1.02f, hwid * 2), H("#EBD2A6"));
                    }
                }
                foreach (var s in new[] { -1f, 1f }) BkBox(walls, hd, uW - 0.14f, uW, 0.1f, 2.75f, ac + s * ((a1 - a0) / 2 + 0.1f) - 0.06f, ac + s * ((a1 - a0) / 2 + 0.1f) + 0.06f, BkTrim);
                var plateAt = P(uW - 0.12f, 3.1f, ac);
                BkPlate(decor, plateAt, Vector3.right, 1.5f, 0.42f);
                BkText(parent, F, "ATMs", plateAt + Vector3.right * 0.07f, Vector3.right, 0.3f, H("#F3E7CE"));
                BkSconce(parent, F, P(uW, 2.4f, a0 - 0.45f), Vector3.right); BkSconce(parent, F, P(uW, 2.4f, a1 + 0.45f), Vector3.right);
                foreach (var adb in atmCentres)
                {
                    float au0 = uW - 0.72f, au1 = uW - 0.04f, w2 = 0.42f;
                    BkBox(wood, hd, au0 - 0.04f, au1, 0f, 0.14f, adb - w2 - 0.04f, adb + w2 + 0.04f, BkBrass);                     // gold base
                    BkBox(wood, hd, au0, au1, 0.14f, 1.6f, adb - w2, adb + w2, H("#9B9488"));                                      // the body
                    BkBox(wood, hd, au0 - 0.2f, au0 + 0.05f, 1.62f, 1.98f, adb - w2 + 0.03f, adb + w2 - 0.03f, H("#A8A296"));       // the hood
                    BkBox(wood, hd, au0 - 0.02f, au1, 1.6f, 1.64f, adb - w2 - 0.02f, adb + w2 + 0.02f, H("#B5AFA2"));
                    BkBox(wood, hd, au0 - 0.03f, au0 + 0.0f, 1.1f, 1.5f, adb - 0.32f, adb + 0.28f, H("#3A3A3C"));                    // the screen's frame
                    BkBox(screens, hd, au0 - 0.04f, au0 - 0.03f, 1.14f, 1.46f, adb - 0.28f, adb + 0.24f, Color.white);
                    BkBox(wood, hd, au0 - 0.05f, au0 - 0.01f, 0.86f, 1.0f, adb - 0.27f, adb + 0.25f, H("#6C675E"));                  // the keypad panel
                    for (int k = 0; k < 6; k++) BkBox(wood, hd, au0 - 0.07f, au0 - 0.05f, 0.9f + (k / 3) * 0.05f, 0.94f + (k / 3) * 0.05f, adb - 0.22f + (k % 3) * 0.1f, adb - 0.15f + (k % 3) * 0.1f, k == 5 ? H("#E4C85A") : H("#D6D1C4"));
                    BkBox(wood, hd, au0 - 0.04f, au0, 0.66f, 0.78f, adb - 0.27f, adb + 0.25f, H("#4A4742"));
                    BkBox(wood, hd, au0 - 0.03f, au0, 0.38f, 0.6f, adb - 0.25f, adb + 0.23f, H("#3E3B36"));                            // the cash slot
                    Solid(P((au0 + au1) / 2, 0.9f, adb), new Vector3(0.8f, 1.8f, w2 * 2 + 0.06f), "ATM");
                    atmPts.Add(BkPoint(parent, "atm", "ATM", "Use", Wl(P(uW - 1.5f, 1.2f, adb)), 1.5f));
                }
                CLight(parent, "ATM light", Wl(P(uW - 1.0f, 2.2f, ac)), new Color(1f, 0.85f, 0.65f), 4.2f, 0.9f);
                // the waiting chairs on the right wall with a little table (flowers), a wood door beyond
                var tAt = P(6.55f, 0, 3.0f);
                CModel("cafe_coffee_table", parent, Wl(tAt), Fc(Quaternion.identity), 0.7f, true, 0.8f);
                CModel("cafe_hydrangea", parent, Wl(tAt + Vector3.up * coffeeTop * 0.7f), Fc(Quaternion.identity), 0.55f, false);
                foreach (var cdb in new[] { 2.05f, 3.95f }) Armchair(P(6.45f, 0, cdb), P(4.0f, 0, cdb), bkUphNavy, atmSeats);
                BkBox(wood, hd, uW - 0.07f, uW, 0f, 2.3f, 4.6f, 5.6f, BkWood);
                BkBox(wood, hd, uW - 0.1f, uW - 0.07f, 0.25f, 2.1f, 4.7f, 5.5f, BkWoodLt); BkBox(wood, hd, uW - 0.13f, uW - 0.1f, 0.35f, 2.0f, 4.8f, 5.4f, BkWood);
                BkBox(wood, hd, uW - 0.16f, uW - 0.1f, 0f, 2.38f, 4.5f, 4.6f, BkWoodDk); BkBox(wood, hd, uW - 0.16f, uW - 0.1f, 0f, 2.38f, 5.6f, 5.7f, BkWoodDk); BkBox(wood, hd, uW - 0.16f, uW - 0.1f, 2.3f, 2.38f, 4.5f, 5.7f, BkWoodDk);
                BkBox(wood, hd, uW - 0.2f, uW - 0.15f, 1.0f, 1.12f, 4.7f, 4.78f, BkBrass);
                BkPainting(decor, new Vector3(-hw + 0.06f, 1.85f, -hd + 1.8f), Vector3.right, 1.0f, 0.75f);
                BkPendant(parent, F, decor, glows, -5.9f, -hd + 8.0f, 0.8f, 0.36f, 0.8f);
                foreach (var pdb in new[] { 5.9f, 9.7f }) CModel("cafe_plant_tall", parent, Wl(P(6.7f, 0, pdb)), Fc(Look(P(6.7f, 0, pdb), P(0, 0, 7.5f))), 1f, true, 0.45f);
                BkZone(parent, "atms", SidBankZone.Kind.Atm, F, P(6.2f, 0, 8.0f), new Vector3(2.6f, 3f, 3.8f), atmPts);
            }

            // =========================================== the entrance: a mat, two plants, the big pendants, the front windows' sconces
            {
                BkBox(rugs, hd, -1.45f, 1.45f, 0.003f, 0.013f, 2 * hd - 1.15f, 2 * hd - 0.3f, BkRugBorder); BkBox(rugs, hd, -1.33f, 1.33f, 0.013f, 0.02f, 2 * hd - 1.03f, 2 * hd - 0.42f, BkRugBlue);
                foreach (var pu in new[] { -2.2f, 2.4f }) CModel("cafe_plant_tall", parent, Wl(P(pu, 0, 2 * hd - 0.55f)), Fc(Look(P(pu, 0, 2 * hd - 0.55f), P(0, 0, 6f))), 1f, true, 0.45f);
                foreach (var pu in new[] { -3.0f, 0.2f, 3.4f }) BkPendant(parent, F, decor, glows, -pu, -hd + 6.2f, 0.9f, 0.5f, 0.95f);
                foreach (var x in new[] { -6.35f, -3.0f, 3.0f, 6.35f }) BkSconce(parent, F, new Vector3(x, 2.4f, hd), Vector3.back);
                CLight(parent, "Fill light", Wl(P(0, h - 0.6f, 2.0f)), new Color(1f, 0.87f, 0.7f), 9f, 0.5f);
                CLight(parent, "Fill light", Wl(P(0, h - 0.6f, 7.5f)), new Color(1f, 0.87f, 0.7f), 9f, 0.5f);
                BkZone(parent, "waiting", SidBankZone.Kind.Waiting, F, P(0.25f, 0, 7.3f), new Vector3(5.0f, 3f, 3.4f), waitSeats);
                BkZone(parent, "tellers", SidBankZone.Kind.Teller, F, P(1.6f, 0, 3.4f), new Vector3(8.0f, 3f, 3.2f), tellerPts);
                BkZone(parent, "entrance", SidBankZone.Kind.Entrance, F, P(0, 0, 2 * hd - 0.9f), new Vector3(3.0f, 3f, 1.8f), Enumerable.Empty<SidInteractable>());
            }
            // a townsperson waiting in one of the armchairs
            if (waitSeats.Count > 0) CExtra(parent, "folk_6", waitSeats[0], false);

            Emit(walls, "Bank walls", parent, F); Emit(wood, "Bank woodwork", parent, F); Emit(counter, "Bank counters", parent, F); Emit(rugs, "Bank rugs", parent, F); Emit(decor, "Bank decor", parent, F);
            Emit(glows, "Bank lamp glow", parent, F, bkGlow, false); Emit(screens, "Bank screens", parent, F, bkScreen, false);
            BkLog.Add("room: seats " + (waitSeats.Count + atmSeats.Count + consultSeats.Count) + " (waiting " + waitSeats.Count + ", atm corner " + atmSeats.Count + ", consultation " + consultSeats.Count + "), tellers " + tellerPts.Count + ", atms " + atmPts.Count + ", lights " + parent.GetComponentsInChildren<Light>(true).Length);
        }
    }
}
