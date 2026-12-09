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
    /// <summary>The Sidney Library's furniture and interaction points (see SidneyLibraryRoom.cs for the plan).  The shelves,
    /// island bookcases, rugs, reception desk and lamps are drawn here (MB); the armchairs, round tables, plants and
    /// sconces are the café's models, reused (the armchairs in the concept's olive).</summary>
    public static partial class SidneyPolish
    {
        /// <summary>A double-sided island bookcase along z: open shelves of books on both long sides, a top deck with stacks
        /// of pastel books lying flat.</summary>
        static void LIsland(MB mb, Matrix4x4 M, float w, float len, float h)
        {
            BoxM(mb, M, new Vector3(0, 0.06f, 0), new Vector3(w, 0.12f, len), LWoodDk);
            BoxM(mb, M, new Vector3(0, h / 2, 0), new Vector3(0.05f, h, len - 0.1f), LWoodDk);
            foreach (var s in new[] { -1f, 1f }) BoxM(mb, M, new Vector3(0, h / 2, s * (len / 2 - 0.025f)), new Vector3(w, h, 0.05f), LWood);
            BoxM(mb, M, new Vector3(0, h + 0.025f, 0), new Vector3(w + 0.08f, 0.05f, len + 0.08f), LWoodLt);
            int tiers = 2; float gap = (h - 0.12f) / tiers;
            foreach (var sx in new[] { -1f, 1f })
                for (int i = 0; i < tiers; i++)
                {
                    float y = 0.12f + i * gap;
                    BoxM(mb, M, new Vector3(sx * (w / 4 + 0.01f), y + 0.015f, 0), new Vector3(w / 2 - 0.05f, 0.03f, len - 0.1f), LWood);
                    float z = -len / 2 + 0.08f; int guard = 0;
                    while (z < len / 2 - 0.1f && guard++ < 90)
                    {
                        float bw = 0.022f + (float)libRng.NextDouble() * 0.03f, bh = Mathf.Min(gap - 0.07f, 0.17f + (float)libRng.NextDouble() * 0.15f);
                        if (libRng.NextDouble() < 0.05) { z += 0.07f; continue; }
                        BoxM(mb, M, new Vector3(sx * (w / 4 + 0.01f), y + 0.03f + bh / 2, z + bw / 2), new Vector3(0.2f, bh, bw), H(LSpines[libRng.Next(LSpines.Length)]));
                        z += bw + 0.004f;
                    }
                }
            // stacks of books on the top deck
            int stacks = Mathf.Max(3, Mathf.RoundToInt(len / 0.55f));
            for (int i = 0; i < stacks; i++)
            {
                float z = -len / 2 + 0.3f + i * (len - 0.6f) / (stacks - 1); int n = 3 + libRng.Next(3);
                for (int j = 0; j < n; j++)
                    mb.Box(M.MultiplyPoint3x4(new Vector3((float)(libRng.NextDouble() - 0.5) * 0.06f, h + 0.05f + 0.022f + j * 0.044f, z)), new Vector3(0.6f, 0.04f, 0.42f),
                        H(LSpines[libRng.Next(LSpines.Length)]), M.rotation * Quaternion.Euler(0, (float)(libRng.NextDouble() - 0.5) * 12f, 0));
            }
        }

        /// <summary>A rug: a cream border and a green field (a flat box), or a disc.</summary>
        static void LRug(MB mb, Vector3 c, float w, float d)
        {
            LR(mb, c.x - w / 2, c.x + w / 2, 0.003f, 0.013f, c.z - d / 2, c.z + d / 2, LRugBorder);
            LR(mb, c.x - w / 2 + 0.14f, c.x + w / 2 - 0.14f, 0.013f, 0.02f, c.z - d / 2 + 0.14f, c.z + d / 2 - 0.14f, LRugGreen);
        }
        static void LRugDisc(MB mb, Vector3 c, float r, float border = 0.14f)
        {
            mb.Cyl(new Vector3(c.x, 0.003f, c.z), r, 0.01f, LRugBorder, 28);
            mb.Cyl(new Vector3(c.x, 0.013f, c.z), r - border, 0.007f, LRugGreen, 28);
        }
        /// <summary>A round rug pushed into a corner: the disc is cut by the room box (x0..x1, z0..z1), so it ends flat against the walls
        /// instead of running through them. The green field keeps a cream border along the cut too.</summary>
        static void LRugDiscCut(MB mb, Vector3 c, float r, float border, float x0, float x1, float z0, float z1)
        {
            List<Vector3> Ring(float rad, float y, float inset)
            {
                var ring = new List<Vector3>(); int seg = 64;
                for (int k = 0; k < seg; k++)
                {
                    float a = k * Mathf.PI * 2 / seg;
                    ring.Add(new Vector3(Mathf.Clamp(c.x + Mathf.Cos(a) * rad, x0 + inset, x1 - inset), y, Mathf.Clamp(c.z + Mathf.Sin(a) * rad, z0 + inset, z1 - inset)));
                }
                return ring;
            }
            mb.Fan(new Vector3(c.x, 0.0125f, c.z), Ring(r, 0.0125f, 0f), LRugBorder);
            mb.Fan(new Vector3(c.x, 0.0195f, c.z), Ring(r - border, 0.0195f, border), LRugGreen);
        }
        /// <summary>A stadium-shaped rug (an oval): a rectangle between two discs, along z.</summary>
        static void LRugOval(MB mb, Vector3 c, float halfLen, float r)
        {
            foreach (var s in new[] { -1f, 1f }) LRugDisc(mb, new Vector3(c.x, 0, c.z + s * halfLen), r);
            LR(mb, c.x - r, c.x + r, 0.003f, 0.013f, c.z - halfLen, c.z + halfLen, LRugBorder);
            LR(mb, c.x - r + 0.14f, c.x + r - 0.14f, 0.013f, 0.02f, c.z - halfLen, c.z + halfLen, LRugGreen);
        }

        static void LFloorLamp(MB mb, MB glowMb, Vector3 p, float h = 1.6f)
        {
            mb.Cyl(p + Vector3.up * 0.0f, 0.18f, 0.04f, LBrass, 14);
            mb.Cyl(p + Vector3.up * 0.04f, 0.02f, h - 0.4f, LBrass, 8);
            glowMb.Cyl(p + Vector3.up * (h - 0.4f), 0.26f, 0.42f, Color.white, 16, null, 0.17f);
        }

        static void LibFurnish(Transform parent, Room r)
        {
            float hw = LibHW, hd = LibHD, h = LibH;
            var F = r.frame; var rot = F.rotation;
            Vector3 Rl(float px, float y, float db) => new Vector3(-px, y, -hd + db);          // plan to room space
            Vector3 Wl(Vector3 l) => F.MultiplyPoint3x4(l);
            Quaternion Look(Vector3 from, Vector3 to) { var d = to - from; d.y = 0; return Quaternion.LookRotation(d.normalized); }
            Quaternion Fc(Quaternion local) => rot * local;
            float armTop = FurnF("cafe_armchair", "seat_top", 0.47f), tableTop = FurnF("cafe_table_round", "top", 0.745f), coffeeTop = FurnF("cafe_coffee_table", "top", 0.45f);
            var shelves = new MB(); var rugs = new MB(); var decor = new MB(); var glows = new MB(); var desk = new MB();
            var readSeats = new List<SidInteractable>(); var loungeSeats = new List<SidInteractable>(); var stackPoints = new List<SidInteractable>();

            // ================= the wall bookcases: two flanking the back window, the tall one on the party wall, the low one front left
            foreach (var (px, label) in new[] { (-5.1f, "Children's corner"), (5.2f, "Gardening and crafts") })
            {
                var M = Matrix4x4.TRS(new Vector3(-px, 0, -hd + 0.2f), Quaternion.identity, Vector3.one);
                LBookcase(shelves, M, 2.2f, 2.2f, 0.4f, 5);
                Wall(parent, F, new Vector3(-px, 1.1f, -hd + 0.2f), new Vector3(2.2f, 2.2f, 0.4f), "Bookcase");
                stackPoints.Add(LPoint(parent, "shelf", label, "Browse", Wl(new Vector3(-px, 1.0f, -hd + 1.0f)), 1.6f));
            }
            {
                var M = Matrix4x4.TRS(new Vector3(-hw + 0.225f, 0, -hd + 2.5f), Quaternion.Euler(0, 90, 0), Vector3.one);
                LBookcase(shelves, M, 3.7f, 2.6f, 0.45f, 6);
                Wall(parent, F, new Vector3(-hw + 0.225f, 1.3f, -hd + 2.5f), new Vector3(0.45f, 2.6f, 3.7f), "Tall bookcase");
                stackPoints.Add(LPoint(parent, "shelf", "Harbour and local history", "Browse", Wl(new Vector3(-hw + 1.1f, 1.0f, -hd + 2.5f)), 1.8f));
                var L2 = Matrix4x4.TRS(new Vector3(hw - 0.2f, 0, -hd + 8.3f), Quaternion.Euler(0, -90, 0), Vector3.one);
                LBookcase(shelves, L2, 1.8f, 0.95f, 0.4f, 2);
                Wall(parent, F, new Vector3(hw - 0.2f, 0.475f, -hd + 8.3f), new Vector3(0.4f, 0.95f, 1.8f), "Low bookcase");
                CModel("cafe_plant_small", parent, Wl(new Vector3(hw - 0.2f, 0.95f, -hd + 8.3f)), Fc(Quaternion.identity), 0.9f, false);
            }

            // ================= the three island bookcases, each on its own rug
            var islandNames = new[] { "Fiction", "Mysteries and adventures", "New arrivals" };
            for (int i = 0; i < 3; i++)
            {
                float px = (i - 1) * 3.5f; var c = Rl(px, 0, 6.0f);
                LRug(rugs, c, 1.95f, 4.0f);
                LIsland(shelves, Matrix4x4.TRS(c, Quaternion.identity, Vector3.one), 1.0f, 3.3f, 1.0f);
                Wall(parent, F, c + Vector3.up * 0.65f, new Vector3(1.0f, 1.3f, 3.3f), "Island bookcase");
                stackPoints.Add(LPoint(parent, "shelf", islandNames[i], "Browse", Wl(c + Vector3.up * 1.0f), 2.2f));
            }

            // ================= the reading group at the back: a round table, four olive armchairs on a round rug
            {
                // 25% less area (x0.866 across): the rug and the armchair ring shrink, the furniture keeps its size; the rug sits almost against the back wall (under the window)
                const float RS = 0.866f; float rugR = 1.85f * RS;
                var c = new Vector3(0, 0, -hd + 0.06f + rugR);
                LRugDisc(rugs, c, rugR, 0.14f * RS);
                var tb = CModel("cafe_table_round", parent, Wl(c), Fc(Quaternion.identity), 1f, true, 0.8f);
                CModel("cafe_hydrangea", parent, Wl(c + Vector3.up * tableTop), Fc(Quaternion.identity), 1f, false);
                for (int k = 0; k < 3; k++) decor.Box(c + new Vector3(0.22f, tableTop + 0.02f + k * 0.04f, 0.12f), new Vector3(0.28f - k * 0.02f, 0.035f, 0.2f), H(LSpines[(k * 3 + 1) % LSpines.Length]), Quaternion.Euler(0, 20 + k * 25, 0));
                float ao = 0.95f * RS;
                foreach (var (dx, dz) in new[] { (-ao, -ao), (ao, -ao), (-ao, ao), (ao, ao) })
                {
                    var at = c + new Vector3(dx, 0, dz); var q = Fc(Look(at, c));
                    var ac = CModel("cafe_armchair", parent, Wl(at), q, 1f, true, 0.85f, 0.6f);
                    if (ac) { ac.name = "Armchair"; LTint(ac); }
                    readSeats.Add(LSeat(parent, Wl(at) + q * new Vector3(0, 0, FurnSits("cafe_armchair")[0].y), q, "Armchair", armTop, 0.9f));
                }
            }

            // ================= the lounge on the left: two armchairs, a table, a floor lamp, an oval rug
            {
                var c = Rl(-6.4f, 0, 5.3f);
                LRugOval(rugs, c, 0.9f, 1.15f);
                CModel("cafe_coffee_table", parent, Wl(c), Fc(Quaternion.identity), 1f, true, 0.8f);
                CModel("cafe_hydrangea", parent, Wl(c + Vector3.up * coffeeTop), Fc(Quaternion.identity), 0.8f, false);
                foreach (var dz in new[] { -1.0f, 1.0f })
                {
                    var at = c + new Vector3(0, 0, dz); var q = Fc(Look(at, c));
                    var ac = CModel("cafe_armchair", parent, Wl(at), q, 1f, true, 0.85f, 0.6f);
                    if (ac) { ac.name = "Armchair"; LTint(ac); }
                    loungeSeats.Add(LSeat(parent, Wl(at) + q * new Vector3(0, 0, FurnSits("cafe_armchair")[0].y), q, "Armchair", armTop, 0.9f));
                }
                var lp = Rl(-7.5f, 0, 5.3f); LFloorLamp(decor, glows, lp);
                CLight(parent, "Floor lamp light", Wl(lp + Vector3.up * 1.4f), new Color(1f, 0.8f, 0.5f), 5.5f, 1.0f);
                Wall(parent, F, lp + Vector3.up * 0.8f, new Vector3(0.4f, 1.6f, 0.4f), "Floor lamp");
            }

            // ================= plants in the corners and between the bookcases, the entrance mat
            foreach (var (px, db) in new[] { (-7.3f, 0.7f), (-3.4f, 0.7f), (3.5f, 0.7f), (6.85f, 0.85f) })
            {
                var at = Rl(px, 0, db);
                CModel("cafe_plant_tall", parent, Wl(at), Fc(Look(at, Rl(0, 0, 5f))), 1f, true, 0.45f);
            }
            LR(rugs, -1.85f, 1.85f, 0.003f, 0.013f, hd - 1.15f, hd - 0.25f, LRugBorder); LR(rugs, -1.71f, 1.71f, 0.013f, 0.02f, hd - 1.01f, hd - 0.39f, LRugGreen);

            // ================= the curved reception and circulation desk, near the front-left corner (the C opens towards the room).
            // 30% smaller than before (x0.7 in plan); the whole round rug is visible and clear of both walls.
            const float DS = 0.7f;
            float rMid = 1.3f * DS, deskRug = 2.15f * DS;
            Vector3 deskC = new Vector3(-hw + deskRug + 0.15f, 0, hd - deskRug - 0.15f); float open = 270f;   // the C opens towards the north aisle (along the west wall); the whole round rug fits: 15 cm clear of both walls
            {
                LRugDisc(rugs, deskC, deskRug, 0.14f * DS);
                int n = 18; float a0 = open + 45f, a1 = open - 45f + 360f;
                for (int k = 0; k < n; k++)
                {
                    float phi = Mathf.Lerp(a0, a1, (k + 0.5f) / n) * Mathf.Deg2Rad;
                    var p = new Vector2(Mathf.Cos(phi), Mathf.Sin(phi)) * rMid;                    // plan offset (px, db)
                    var local = deskC + new Vector3(-p.x, 0, p.y);                                 // room space
                    var tan = new Vector3(Mathf.Sin(phi), 0, Mathf.Cos(phi)) * 1f;               // the tangent in room space: plan (-sin, cos) -> (x = sin, z = cos)
                    float yaw = Mathf.Atan2(tan.x, tan.z) * Mathf.Rad2Deg; float segLen = (a1 - a0) / n * Mathf.Deg2Rad * rMid * 1.12f;
                    var q = Quaternion.Euler(0, yaw, 0);
                    desk.Box(local + Vector3.up * 0.55f, new Vector3(0.7f * DS, 1.0f, segLen), LWood, q);
                    desk.Box(local + Vector3.up * 1.05f, new Vector3(0.82f * DS, 0.06f, segLen), LWoodLt, q);
                    desk.Box(local + Vector3.up * 0.06f, new Vector3(0.78f * DS, 0.12f, segLen), LWoodDk, q);
                    if (k % 2 == 0) LWallYaw(parent, F, local + Vector3.up * 0.55f, new Vector3(0.75f * DS, 1.1f, segLen * 1.9f), yaw, "Desk");
                }
                // the chair inside the C, facing the monitor at the back of the desk (you can sit on it), a monitor, a lamp, books and flowers on top
                var dir = new Vector3(-Mathf.Cos(open * Mathf.Deg2Rad), 0, Mathf.Sin(open * Mathf.Deg2Rad));
                var chairAt = deskC + dir * 0.02f; var cq = Fc(Quaternion.LookRotation(-dir));
                var chair = CModel("cafe_chair", parent, Wl(chairAt), cq, 1f, true, 0.75f, 0.55f); if (chair) chair.name = "Librarian's chair";
                LSeat(parent, Wl(chairAt) + cq * new Vector3(0, 0, FurnSits("cafe_chair")[0].y), cq, "Chair", FurnF("cafe_chair", "seat_top", 0.5f), 0.9f);
                float phiM = (open + 180f) * Mathf.Deg2Rad;
                var monAt = deskC + new Vector3(-Mathf.Cos(phiM), 0, Mathf.Sin(phiM)) * rMid + Vector3.up * 1.08f; var inward = Quaternion.LookRotation(new Vector3(Mathf.Cos(phiM), 0, -Mathf.Sin(phiM)));
                decor.Box(monAt + Vector3.up * 0.25f, new Vector3(0.5f, 0.32f, 0.03f), H("#2E3138"), inward);
                decor.Box(monAt + Vector3.up * 0.25f + inward * Vector3.forward * 0.017f, new Vector3(0.46f, 0.28f, 0.01f), H("#8EC1D8"), inward);
                decor.Box(monAt + Vector3.up * 0.05f, new Vector3(0.08f, 0.1f, 0.06f), H("#2E3138"), inward);
                float phiL = (open + 120f) * Mathf.Deg2Rad;
                var lampAt = deskC + new Vector3(-Mathf.Cos(phiL), 0, Mathf.Sin(phiL)) * rMid + Vector3.up * 1.08f;
                decor.Cyl(lampAt, 0.09f, 0.03f, LBrass, 12); decor.Cyl(lampAt + Vector3.up * 0.03f, 0.012f, 0.3f, LBrass, 8); glows.Cyl(lampAt + Vector3.up * 0.28f, 0.16f, 0.2f, Color.white, 12, null, 0.09f);
                CLight(parent, "Desk lamp light", Wl(lampAt + Vector3.up * 0.5f), new Color(1f, 0.8f, 0.5f), 4.5f, 0.9f);
                float phiB = (open + 235f) * Mathf.Deg2Rad;
                var bkAt = deskC + new Vector3(-Mathf.Cos(phiB), 0, Mathf.Sin(phiB)) * rMid + Vector3.up * 1.08f;
                for (int k = 0; k < 4; k++) decor.Box(bkAt + Vector3.up * (0.02f + k * 0.045f), new Vector3(0.34f - k * 0.02f, 0.04f, 0.24f), H(LSpines[(k * 2 + 2) % LSpines.Length]), Quaternion.Euler(0, k * 15 + yawOf(phiB), 0));
                float phiF = (open + 285f) * Mathf.Deg2Rad;
                CModel("cafe_hydrangea", parent, Wl(deskC + new Vector3(-Mathf.Cos(phiF), 0, Mathf.Sin(phiF)) * rMid + Vector3.up * 1.08f), Fc(Quaternion.identity), 0.8f, false);
                var deskPt = LPoint(parent, "desk", "Circulation desk", "Ask", Wl(deskC + dir * 1.1f + Vector3.up * 1.0f), 1.3f);
                var keeper = Spot(parent, "Librarian's spot", Wl(chairAt + dir * 0.0f), r.Yaw(0));
                keeper.name = "Librarian's spot";
                LZone(parent, "reception", SidLibraryZone.Kind.Reception, F, deskC, new Vector3(3.2f, 3f, 3.2f), new[] { deskPt });
            }

            // ================= the notice board point, the zones for the gameplay to come
            // (the board hangs on the east wall by the front corner: SidLibrary.BoardCentre)
            var boardPt = LPoint(parent, "board", "Community board", "Read", Wl(SidLibrary.BoardPoint), 1.4f);
            LZone(parent, "stacks", SidLibraryZone.Kind.Stacks, F, Rl(0, 0, 6.0f), new Vector3(11.5f, 3f, 4.4f), stackPoints);
            LZone(parent, "reading", SidLibraryZone.Kind.Reading, F, new Vector3(0, 0, -hd + 0.06f + 1.85f * 0.866f), new Vector3(3.6f, 3f, 3.6f), readSeats);
            LZone(parent, "lounge", SidLibraryZone.Kind.Lounge, F, Rl(-6.4f, 0, 5.3f), new Vector3(3.0f, 3f, 3.6f), loungeSeats);
            LZone(parent, "community", SidLibraryZone.Kind.Community, F, SidLibrary.BoardZone, new Vector3(2.2f, 3f, 1.8f), new[] { boardPt });
            LZone(parent, "entrance", SidLibraryZone.Kind.Entrance, F, Rl(0, 0, 9.0f), new Vector3(2.6f, 3f, 2.0f), Enumerable.Empty<SidInteractable>());

            // ================= readers: a townsperson in the reading group, one in the lounge
            if (readSeats.Count > 0) CExtra(parent, "folk_6", readSeats[0], false);
            if (loungeSeats.Count > 0) CExtra(parent, "folk_15", loungeSeats[0], false);

            Emit(shelves, "Library shelves", parent, F); Emit(rugs, "Library rugs", parent, F); Emit(desk, "Library desk", parent, F); Emit(decor, "Library decor", parent, F);
            Emit(glows, "Library lamp glow", parent, F, libGlow, false);
            LibLog.Add("room: seats " + (readSeats.Count + loungeSeats.Count) + " (reading " + readSeats.Count + ", lounge " + loungeSeats.Count + "), shelves " + stackPoints.Count + ", lights " + parent.GetComponentsInChildren<Light>(true).Length);
        }
        static float yawOf(float phi) => phi * Mathf.Rad2Deg;
    }
}
