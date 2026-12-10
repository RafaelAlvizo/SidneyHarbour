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
    /// <summary>The department store's sales floor, below the town: 30 m wide, 22 m deep, 5 m high.  Room space: origin at the floor's
    /// centre, +z towards the street and the door.  Plans are drawn in (u, db): u is the viewer's right as you walk in and face the
    /// back wall (x = -u), db the distance from the back wall (z = -hd + db).
    /// The five approved section images, one open floor as in the grocery image (5): salmon tiles, peach walls, honey beams and
    /// bronze dome pendants; each section under its cloud sign:
    /// · Gardening (left wall, by three windows onto the side street): pegboards of tools, shelves of seeds and soil and of pots, a
    ///   long garden table on a green rug, a round display, potted flowers under the windows (image 4);
    /// · Cleaning (back wall, left): shelves of pastel jugs and sprays, the mop corner, a display table and an oval counter on a beige
    ///   rug (image 3);
    /// · Appliances (back wall, right): washers under a towel shelf, French-door fridges, two ranges under a chimney hood, the small
    ///   appliance hutch, two display counters of mixers, fryers, toasters, kettles and coffee makers (image 2);
    /// · Furniture (right wall): a bedroom, a dining set, the leather-sofa and the cream-sofa living rooms with their tables, lamps,
    ///   bookcases and rugs (image 1);
    /// · Grocery / Food (the middle, first thing you see): the produce stand of fruit crates and jars on an olive rug, curved shelves
    ///   either side, a gondola of jars and boxes behind, gold planters at the corners, the sign on two posts (image 5).
    /// The checkout and a stack of baskets by the door.  Each section's shop point (E: its own shop window) stands in the aisle in
    /// front of its main display, under its sign, at least 6 m from the next one.
    ///
    /// Static POV (SidLocationView, DpView): inside, the whole floor is seen from in front and above with the door wall and the
    /// ceiling taken away, so those are meshes of their own ("Shell front wall", "Shell ceiling"), and what hangs from them (the
    /// pendants and downlights, the cloud signs on their rods, the painting and window views of the door wall) is on the view's
    /// cutaway list too.  Each section's fixtures are clickable themselves (SidClickProxy: a click on a sofa walks you to the
    /// Furniture point and opens its shop), and each section wears a marker (its icon and name) where its sign hangs.</summary>
    public static partial class SidneyPolish
    {
        const float DpHW = 15f, DpHD = 11f, DpH = 4.6f;
        static readonly Color DpTileA = H("#E8AC85"), DpTileB = H("#E4A47C"), DpGrout = H("#CC9070"), DpWall = H("#F1CBA6"), DpWallHi = H("#F6D9BC"),
            DpCeil = H("#FBEEDC"), DpBeam = H("#D9A462"), DpBase = H("#C98A4B");

        static Room DpRoom(Transform root, Vector3 above, float yaw, out Transform arrive, out Transform roomRoot)
        {
            roomRoot = new GameObject("Room").transform; roomRoot.SetParent(root); roomRoot.gameObject.AddComponent<SidRoom>();
            float hw = DpHW, hd = DpHD, h = DpH;
            var r = new Room { frame = Matrix4x4.TRS(new Vector3(above.x, DpRoomY, above.z), Quaternion.Euler(0, yaw, 0), Vector3.one), hw = hw, hd = hd, height = h, doorX = 0 };
            roomRoot.position = r.frame.GetColumn(3); roomRoot.rotation = r.frame.rotation;
            dpCut.Clear(); dpMarkers.Clear();
            var F = r.frame; float t = 0.2f;
            Wall(roomRoot, F, new Vector3(0, -0.1f, 0), new Vector3(hw * 2 + t * 2, 0.2f, hd * 2 + t * 2), "Floor");
            Wall(roomRoot, F, new Vector3(0, h + 0.1f, 0), new Vector3(hw * 2 + t * 2, 0.2f, hd * 2 + t * 2), "Ceiling");
            foreach (var sx in new[] { -1f, 1f }) Wall(roomRoot, F, new Vector3(sx * (hw + t / 2), h / 2, 0), new Vector3(t, h, hd * 2));
            foreach (var sz in new[] { -1f, 1f }) Wall(roomRoot, F, new Vector3(0, h / 2, sz * (hd + t / 2)), new Vector3(hw * 2 + t * 2, h, t));
            // (inside the door mat, a few steps into the picture of the fixed view and out of the door's own reach)
            arrive = Spot(roomRoot, "Arrive", r.L(0, 0.05f, hd - 2.7f), r.Yaw(180));
            DpShell(roomRoot, r);
            DpFurnish(roomRoot, r);
            DpView(roomRoot, r);
            return r;
        }

        // what the fixed view takes away (the door wall, the ceiling and what hangs from them), and where each section's marker
        // floats (room frame), gathered while the room is built
        static readonly List<Renderer> dpCut = new List<Renderer>();
        static readonly Dictionary<string, Vector3> dpMarkers = new Dictionary<string, Vector3>();
        static readonly (float u, float db)[] DpColumns = { (-9.2f, 13.2f), (7.9f, 13.6f) };
        const float DpEntranceW = 3.0f, DpFrameBulk = 1.8f;
        static void DpCutAway(GameObject go) { if (go) dpCut.AddRange(go.GetComponentsInChildren<Renderer>(true)); }

        /// <summary>The store's fixed view (SH-040, SidLocationView; the Harbor Arcade's was the first): the room box and the
        /// diorama frame for the camera, what it takes away, its name and hint (shown as you come in), and the five sections'
        /// markers.  No action buttons: a section is opened by clicking its marker or anything that stands in it.  The way out
        /// is filled in by DeptStore once the door exists.</summary>
        static void DpView(Transform roomRoot, Room r)
        {
            DioramaFrame(roomRoot, r, DpEntranceW, DpFrameBulk, DpColumns.Select(c => new Vector3(-c.u, -r.hd + c.db, 0.32f)));
            var v = roomRoot.gameObject.AddComponent<SidLocationView>();
            v.title = DpRootName; v.hint = "Click a section to shop"; v.emoji = ""; v.accent = H("#D9783F");
            v.actions = new string[0];
            v.halfWidth = r.hw; v.halfDepth = r.hd; v.height = r.height;
            var (ec, es) = DioramaEntrance(r, DpEntranceW); v.entranceCentre = ec; v.entranceSize = es;
            v.framePoints = DioramaCorners(r, DpEntranceW, DpFrameBulk);
            // (the arcade's long lens, from a little higher: the hall is deeper for its width than the arcade, so the steeper
            // look fills a wide screen top to bottom as well as edge to edge, and shows more of the floor behind the shelves)
            v.pitch = 40; v.fov = 20;
            v.backdrop = H("#130F17");
            Renderer R(string name) { var t = roomRoot.Find(name); return t ? t.GetComponent<Renderer>() : null; }
            var shellCut = new[] { R("Shell front wall"), R("Shell ceiling") };
            if (shellCut.Any(x => !x) || !R("Diorama frame")) throw new Exception("the department store's cutaway shell pieces are missing");
            v.cutaway = shellCut.Concat(dpCut.Where(x => x)).Distinct().ToArray();
            v.frame = new[] { R("Diorama frame") };
            var points = roomRoot.GetComponentsInChildren<SidInteractable>(true).Where(i => i.kind == SidKind.DepartmentStore).ToList();
            var marked = DpSections.Where(s => dpMarkers.ContainsKey(s) && points.Any(p => p.id == s)).ToList();
            if (marked.Count != DpSections.Length) throw new Exception("a department store section has no marker or shop point (" + string.Join(", ", marked) + ")");
            v.markers = marked.Select(s => points.First(p => p.id == s)).ToArray();
            v.markerPoints = marked.Select(s => dpMarkers[s]).ToArray();
            int proxies = roomRoot.GetComponentsInChildren<SidClickProxy>(true).Length;
            DpLog.Add("fixed view: cutaway " + v.cutaway.Length + " (door wall, ceiling, " + (v.cutaway.Length - 2) + " things hung from them), frame " + v.frame.Length
                + ", pitch " + v.pitch + ", lens " + v.fov + "; markers " + string.Join(", ", marked.Select(s => s + " at " + dpMarkers[s].ToString("F1"))) + "; clickable fixtures " + proxies);
        }

        static void DpShell(Transform parent, Room r)
        {
            float hw = DpHW, hd = DpHD, h = DpH;
            var F = r.frame; var rot = F.rotation;
            // (front: the door wall, top: the ceiling and its beams: the fixed view takes those two away)
            var sh = new MB(); var tiles = new MB(); var front = new MB(); var top = new MB(); var beams = top;
            // ---- the floor: 0.6 m salmon tiles over grout
            LR(sh, -hw, hw, -0.06f, -0.005f, -hd, hd, DpGrout);
            float ts = 0.6f; int nx = Mathf.CeilToInt(2 * hw / ts), nz = Mathf.CeilToInt(2 * hd / ts);
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float x0 = -hw + i * ts + 0.012f, x1 = Mathf.Min(hw, -hw + (i + 1) * ts) - 0.012f, z0 = -hd + j * ts + 0.012f, z1 = Mathf.Min(hd, -hd + (j + 1) * ts) - 0.012f;
                    if (x1 <= x0 || z1 <= z0) continue;
                    var c = ((i + j) % 2 == 0 ? DpTileA : DpTileB) * (0.975f + 0.05f * (float)libRng.NextDouble()); c.a = 1;
                    tiles.Box(new Vector3((x0 + x1) / 2, -0.0025f, (z0 + z1) / 2), new Vector3(x1 - x0, 0.005f, z1 - z0), c);
                }
            // ---- walls: peach plaster, a honey skirting, a cream chair rail, soft pilasters, a white crown
            LR(sh, -hw - 0.1f, hw + 0.1f, 0, h, -hd - 0.1f, -hd, DpWall); LR(sh, -hw - 0.1f, -hw, 0, h, -hd, hd, DpWall); LR(sh, hw, hw + 0.1f, 0, h, -hd, hd, DpWall);
            LR(top, -hw - 0.1f, hw + 0.1f, h, h + 0.1f, -hd - 0.1f, hd + 0.1f, DpCeil);
            void Ring(float y0, float y1, float d, Color c)
            {
                LR(sh, -hw, hw, y0, y1, -hd, -hd + d, c); LR(front, -hw, -3.2f, y0, y1, hd - d, hd, c); LR(front, 3.2f, hw, y0, y1, hd - d, hd, c);
                LR(sh, -hw, -hw + d, y0, y1, -hd, hd, c); LR(sh, hw - d, hw, y0, y1, -hd, hd, c);
            }
            Ring(0f, 0.16f, 0.04f, DpBase); Ring(h - 0.22f, h, 0.1f, H("#FFF8EE"));
            // pilasters every few metres along the walls (lighter peach), and on the front wall either side of the windows
            foreach (var z in new[] { -hd + 7.5f, -hd + 13.5f, -hd + 19.5f }) { LR(sh, -hw, -hw + 0.12f, 0, h, z - 0.3f, z + 0.3f, DpWallHi); LR(sh, hw - 0.12f, hw, 0, h, z - 0.3f, z + 0.3f, DpWallHi); }
            foreach (var x in new[] { -9f, -3f, 3f, 9f }) LR(sh, x - 0.3f, x + 0.3f, 0, h, -hd, -hd + 0.12f, DpWallHi);
            // ---- the ceiling: honey beams across and along, columns
            foreach (var db in new[] { 4.5f, 9.5f, 14.5f, 19.0f }) LR(beams, -hw, hw, h - 0.32f, h, -hd + db - 0.18f, -hd + db + 0.18f, DpBeam);
            foreach (var u in new[] { -9f, -3f, 3f, 9f }) LR(beams, -u - 0.15f, -u + 0.15f, h - 0.26f, h - 0.02f, -hd, hd, DpBeam * 0.95f);
            foreach (var (cu, cdb) in DpColumns)
            {
                var p = new Vector3(-cu, 0, -hd + cdb);
                LR(sh, p.x - 0.32f, p.x + 0.32f, 0, h, p.z - 0.32f, p.z + 0.32f, DpWallHi);
                LR(sh, p.x - 0.38f, p.x + 0.38f, 0, 0.22f, p.z - 0.38f, p.z + 0.38f, DpBase);
                LR(sh, p.x - 0.4f, p.x + 0.4f, h - 0.5f, h - 0.32f, p.z - 0.4f, p.z + 0.4f, H("#FFF8EE"));
                Wall(parent, F, new Vector3(p.x, h / 2, p.z), new Vector3(0.66f, h, 0.66f), "Column");
            }
            // ---- the front wall from inside: two big windows onto the avenue, the glass double door in the middle
            float fw0 = 3.0f, fw1 = 7.0f, wy0 = 0.9f, wy1 = 3.4f;
            LR(front, -hw - 0.1f, -fw1, 0, h, hd, hd + 0.1f, DpWall); LR(front, fw1, hw + 0.1f, 0, h, hd, hd + 0.1f, DpWall);
            LR(front, -fw0, -1.4f, 0, h, hd, hd + 0.1f, DpWall); LR(front, 1.4f, fw0, 0, h, hd, hd + 0.1f, DpWall);
            LR(front, -1.4f, 1.4f, 3.0f, h, hd, hd + 0.1f, DpWall);
            foreach (var s in new[] { -1f, 1f })
            {
                float a = Mathf.Min(s * fw0, s * fw1), c = Mathf.Max(s * fw0, s * fw1);
                LR(front, a, c, 0, wy0, hd, hd + 0.1f, DpWall); LR(front, a, c, wy1, h, hd, hd + 0.1f, DpWall);
                LR(front, a - 0.12f, a, wy0, wy1, hd - 0.1f, hd, DpBase); LR(front, c, c + 0.12f, wy0, wy1, hd - 0.1f, hd, DpBase);
                LR(front, a - 0.12f, c + 0.12f, wy1, wy1 + 0.12f, hd - 0.1f, hd, DpBase); LR(front, a - 0.2f, c + 0.2f, wy0 - 0.08f, wy0, hd - 0.28f, hd, DpBase);
                LR(front, (a + c) / 2 - 0.04f, (a + c) / 2 + 0.04f, wy0, wy1, hd - 0.06f, hd, DpBase);
                LR(front, a, c, 2.6f, 2.66f, hd - 0.06f, hd, DpBase);
                var view = Card(parent, "Window view", F.MultiplyPoint3x4(new Vector3((a + c) / 2, (wy0 + wy1) / 2, hd - 0.004f)), rot * Vector3.back, rot * Vector3.up, c - a, wy1 - wy0, cafeDay);
                view.shadowCastingMode = ShadowCastingMode.Off; dpCut.Add(view);
                CLight(parent, "Window daylight (front)", F.MultiplyPoint3x4(new Vector3((a + c) / 2, 2.0f, hd - 1.0f)), new Color(0.95f, 0.96f, 1f), 4.5f, 0.45f);
            }
            // the door: two glass leaves (the avenue behind them), honey frames, brass pulls
            {
                float dz = hd - 0.05f;
                LR(front, -1.4f, -1.25f, 0, 3.0f, dz - 0.05f, hd, DpBase); LR(front, 1.25f, 1.4f, 0, 3.0f, dz - 0.05f, hd, DpBase); LR(front, -1.4f, 1.4f, 2.85f, 3.0f, dz - 0.05f, hd, DpBase);
                foreach (var s in new[] { -1f, 1f })
                {
                    float x0 = s > 0 ? 0.02f : -1.25f, x1 = s > 0 ? 1.25f : -0.02f;
                    LR(front, x0, x1, 0.0f, 0.25f, dz - 0.04f, dz, DpBase); LR(front, x0, x1, 2.6f, 2.85f, dz - 0.04f, dz, DpBase);
                    LR(front, x0, x0 + 0.08f, 0, 2.85f, dz - 0.04f, dz, DpBase); LR(front, x1 - 0.08f, x1, 0, 2.85f, dz - 0.04f, dz, DpBase);
                    LR(front, s * 0.2f - 0.025f, s * 0.2f + 0.025f, 0.9f, 1.9f, dz - 0.1f, dz - 0.04f, H("#C79A3B"));
                    var dv = Card(parent, "Window view", F.MultiplyPoint3x4(new Vector3((x0 + x1) / 2, 1.42f, hd - 0.004f)), rot * Vector3.back, rot * Vector3.up, x1 - x0 - 0.16f, 2.35f, cafeDay);
                    dv.shadowCastingMode = ShadowCastingMode.Off; dpCut.Add(dv);
                }
            }
            // ---- the gardening windows on the left wall (u = -15: room x = +hw), the side street outside
            foreach (var db in new[] { 4.6f, 10.6f, 16.6f })
            {
                float z = -hd + db, ww = 1.3f, y0 = 1.0f, y1 = 3.7f;
                LR(sh, hw - 0.12f, hw, y0 - 0.1f, y1 + 0.12f, z - ww - 0.12f, z - ww, DpBase); LR(sh, hw - 0.12f, hw, y0 - 0.1f, y1 + 0.12f, z + ww, z + ww + 0.12f, DpBase);
                LR(sh, hw - 0.12f, hw, y1, y1 + 0.12f, z - ww, z + ww, DpBase); LR(sh, hw - 0.3f, hw, y0 - 0.1f, y0, z - ww - 0.15f, z + ww + 0.15f, DpBase);
                LR(sh, hw - 0.06f, hw, y0, y1, z - 0.04f, z + 0.04f, DpBase);
                for (int k = 1; k < 3; k++) LR(sh, hw - 0.06f, hw, y0 + k * (y1 - y0) / 3 - 0.03f, y0 + k * (y1 - y0) / 3 + 0.03f, z - ww, z + ww, DpBase);
                var view = Card(parent, "Window view", F.MultiplyPoint3x4(new Vector3(hw - 0.004f, (y0 + y1) / 2, z)), rot * Vector3.left, rot * Vector3.up, ww * 2, y1 - y0, dpGardenDay);
                view.shadowCastingMode = ShadowCastingMode.Off;
                CLight(parent, "Window daylight (garden)", F.MultiplyPoint3x4(new Vector3(hw - 1.2f, 2.3f, z)), new Color(0.98f, 0.97f, 0.92f), 5.0f, 0.55f);
            }
            Emit(tiles, "Department store floor tiles", parent, F); Emit(sh, "Department store shell", parent, F);
            Emit(front, "Shell front wall", parent, F); Emit(top, "Shell ceiling", parent, F);
        }

        static void DpFurnish(Transform parent, Room r)
        {
            float hw = DpHW, hd = DpHD, h = DpH;
            var F = r.frame; var rot = F.rotation;
            Vector3 P(float u, float y, float db) => new Vector3(-u, y, -hd + db);
            Vector3 Wp(float u, float y, float db) => F.MultiplyPoint3x4(P(u, y, db));
            // yaw (room space) that turns a model's front (+z) towards the plan direction (du, ddb)
            float Face(float du, float ddb) => Mathf.Atan2(-du, ddb) * Mathf.Rad2Deg;
            Quaternion Q(float yaw) => rot * Quaternion.Euler(0, yaw, 0);
            const float ToDoor = 0f, ToBack = 180f, ToRight = -90f, ToLeft = 90f;    // facing +db, -db, +u, -u
            GameObject Put(string id, float u, float db, float yaw, float y = 0, float sc = 1f, bool col = true, float shrink = 0.9f, float maxH = 99f) => DpModel(id, parent, Wp(u, y, db), Q(yaw), sc, col, shrink, maxH);
            float Dep(string id) => DpSize(id).z; float Wid(string id) => DpSize(id).x; float Hgt(string id) => DpSize(id).y;
            // (frontDecor: on the door wall; hung: the rods and posts of the signs: both go when the fixed view takes those away)
            var decor = new MB(); var frontDecor = new MB(); var hung = new MB(); var rugs = new List<(float u0, float u1, float db0, float db1, string mat)>();
            var points = new Dictionary<string, SidInteractable>();
            var doorAt = new Vector2(0, 2 * hd);

            void Rug(float u0, float u1, float db0, float db1, string mat) => rugs.Add((u0, u1, db0, db1, mat));
            void Painting(Vector3 centre, Vector3 normal, float w, float hh, int variant)
            {
                var M = Matrix4x4.TRS(centre, Quaternion.LookRotation(normal), Vector3.one);
                bool onDoorWall = normal.z < -0.5f; var into = onDoorWall ? frontDecor : decor;
                BoxM(into, M, new Vector3(0, 0, 0.03f), new Vector3(w + 0.16f, hh + 0.16f, 0.06f), H("#C98A4B"));
                BoxM(into, M, new Vector3(0, 0, 0.065f), new Vector3(w + 0.04f, hh + 0.04f, 0.02f), H("#F6EBD6"));
                var c = Card(parent, "Painting", F.MultiplyPoint3x4(M.MultiplyPoint3x4(new Vector3(0, 0, 0.078f))), rot * normal, rot * Vector3.up, w - 0.1f, hh - 0.1f, dpPaintings[variant % dpPaintings.Length]);
                c.receiveShadows = false;
                if (onDoorWall) dpCut.Add(c);
            }
            // a cloud sign hung from the ceiling on two rods, turned to the door (or the given yaw); bottom at y0.  The fixed view
            // takes it away with the ceiling it hangs from, and floats the section's marker there instead (at markAt, or over
            // where the sign hung)
            void Sign(string section, float u, float db, float y0, float sc, float? yaw = null, bool rods = true, Vector3? markAt = null)
            {
                float yy = yaw ?? Face(doorAt.x - u, doorAt.y - db);
                var go = Put("dept_sign_" + section, u, db, yy, y0, sc, false);
                if (go) { go.name = "Sign " + section; foreach (var rr in go.GetComponentsInChildren<MeshRenderer>()) rr.shadowCastingMode = ShadowCastingMode.Off; }
                DpCutAway(go);
                dpMarkers[section] = markAt ?? P(u, 2.3f, db);
                var q = Quaternion.Euler(0, yy, 0); float top = y0 + 1.95f * sc;
                if (rods) foreach (var s in new[] { -1f, 1f })
                {
                    var a = P(u, 0, db) + q * new Vector3(s * 0.9f * sc, 0, 0);
                    hung.Box(new Vector3(a.x, (top - 0.1f + h) / 2, a.z), new Vector3(0.025f, h - top + 0.1f, 0.025f), H("#B9813A"));
                }
            }
            void Pendant(float u, float db, float drop = 1.22f)
            {
                DpCutAway(Put("dept_pendant", u, db, 0, h, 1f, false));
                CLight(parent, "Pendant light", Wp(u, h - drop - 0.4f, db), new Color(1f, 0.83f, 0.58f), 6.5f, 0.85f);
            }
            void Down(float u, float db) => DpCutAway(Put("dept_downlight", u, db, 0, h, 1f, false));
            // everything solid a section's block has put in the room since child `begin` (its shelves, tables, sofas, benches...) is
            // clickable itself: a click on it walks you to the section's shop point and opens its shop
            void Claim(int begin, SidInteractable point)
            {
                for (int i = begin; i < parent.childCount; i++)
                {
                    var g = parent.GetChild(i).gameObject;
                    if (!g.GetComponent<Collider>() || g.GetComponent<SidClickProxy>() || g.GetComponent<SidInteractable>()) continue;
                    var cp = g.AddComponent<SidClickProxy>(); cp.use = point; cp.anchor = false;
                }
            }
            void OnTop(string id, float u, float db, float topY, float yaw, float sc = 1f) => Put(id, u, db, yaw, topY, sc, false);
            void Shelf(string id, float u, float db, float yaw, float wallBack = 0.02f) => Put(id, u, db, yaw, 0, 1f, true, 0.95f);

            // ============================================================ Gardening: the left wall (u = -15), db 0 .. 21
            {
                int begin = parent.childCount;
                float wallU = -hw;
                // shelving between the windows, facing the room (+u)
                Shelf("dept_shelf_seeds", wallU + Dep("dept_shelf_seeds") / 2 + 0.02f, 7.6f, ToRight);
                Shelf("dept_shelf_pots", wallU + Dep("dept_shelf_pots") / 2 + 0.02f, 13.6f, ToRight);
                Shelf("dept_shelf_seeds", wallU + Dep("dept_shelf_seeds") / 2 + 0.02f, 19.6f, ToRight);
                // low plant benches under the three windows with potted flowers
                foreach (var wdb in new[] { 4.6f, 10.6f, 16.6f })
                {
                    float bu = wallU + 0.4f;
                    LR(decor, -(bu + 0.35f), -(bu - 0.35f), 0f, 0.42f, -hd + wdb - 1.2f, -hd + wdb + 1.2f, H("#D9A462"));
                    LR(decor, -(bu + 0.38f), -(bu - 0.38f), 0.42f, 0.47f, -hd + wdb - 1.25f, -hd + wdb + 1.25f, H("#E6B877"));
                    Wall(parent, F, P(bu, 0.25f, wdb), new Vector3(0.76f, 0.5f, 2.5f), "Plant bench");
                    var pots = new[] { "dept_pot_daisies", "dept_pot_pink", "dept_pot_white_daisies", "dept_pot_purple" };
                    for (int k = 0; k < 4; k++) OnTop(pots[(k + (int)wdb) % 4], bu + ((k % 2) * 2 - 1) * 0.06f, wdb - 0.9f + k * 0.6f, ToRight, 0.47f, 0.9f);
                }
                // the back wall: the tool pegboard, the hand-tool board with the hose reel under it, a leafy plant in the corner
                Put("dept_pegboard_tools", -12.9f, 0.08f, ToDoor, 0, 1f, true);
                Put("dept_pegboard_small", -10.4f, 0.06f, ToDoor, 0.95f, 1f, false);
                Wall(parent, F, P(-10.4f, 1.7f, 0.15f), new Vector3(1.5f, 1.5f, 0.3f), "Hand tool board");
                Put("dept_hose_reel", -10.7f, 0.45f, ToDoor, 0, 1f, true, 0.8f);
                Put("dept_pruners", -10.05f, 0.22f, ToDoor, 0.95f + 0.76f, 1f, false);
                Put("dept_gloves", -9.85f, 0.2f, ToDoor, 0.95f + 0.76f, 1f, false);
                Put("dept_leafy_plant", -14.4f, 0.55f, ToDoor, 0, 1.1f, true, 0.6f);
                Put("dept_tree_pot", -9.4f, 0.6f, ToDoor, 0, 1f, true, 0.5f);
                // the garden table on its green rug (long side to the aisle), its tools and flowers
                float tu = -11.7f, tdb = 9.8f;
                Rug(tu - 1.35f, tu + 1.35f, tdb - 1.9f, tdb + 1.9f, "Olive");
                Put("dept_garden_table", tu, tdb, ToRight, 0, 1f, true, 0.98f);
                float top = DpF("dept_garden_table", "top", 0.86f);
                OnTop("dept_pot_pink", tu - 0.05f, tdb - 1.0f, top, ToRight, 0.85f);
                OnTop("dept_watering_can", tu + 0.05f, tdb - 0.35f, top, ToRight + 30);
                OnTop("dept_seed_rack", tu + 0.05f, tdb + 0.3f, top, ToRight);
                OnTop("dept_gloves", tu + 0.3f, tdb + 0.75f, top, ToRight + 20);
                OnTop("dept_pot_daisies", tu - 0.1f, tdb + 1.05f, top, ToRight, 0.85f);
                OnTop("dept_pruners", tu + 0.3f, tdb - 0.65f, top, ToRight - 30);
                // the round display with soil bags, a hydrangea in the middle
                Put("dept_round_display", -11.6f, 15.6f, ToRight, 0, 1f, true, 0.85f);
                OnTop("dept_hydrangea", -11.6f, 15.6f, DpF("dept_round_display", "top", 0.86f), ToRight, 1.1f);
                Put("dept_pot_stack", -10.3f, 17.2f, 0, 0, 1f, true); Put("dept_pot_stack", -10.0f, 17.6f, 30, 0, 0.8f, true);
                Put("dept_soil_bag", -13.0f, 17.3f, ToRight + 10, 0, 1f, true); Put("dept_soil_bag", -13.0f, 17.3f, ToRight - 5, 0.22f, 1f, false);
                Put("dept_toolbox", -10.3f, 14.1f, 40, 0, 1f, true);
                Painting(P(-hw + 0.02f, 3.5f, 13.6f), Vector3.left, 1.1f, 0.75f, 0);
                Sign("gardening", -11.7f, 9.8f, 2.8f, 0.78f);
                Pendant(-11.7f, 8.4f); Pendant(-11.7f, 11.4f); Pendant(-11.6f, 15.6f);
                points["gardening"] = DpShopPoint(parent, "gardening", Wp(-9.9f, 1.0f, 9.8f));
                DpZone(parent, "gardening", "gardening", F, P(-12f, 0, 10.5f), new Vector3(6f, 3f, 21f), new[] { points["gardening"] });
                Claim(begin, points["gardening"]);
            }

            // ============================================================ Cleaning: the back wall, u -9 .. -1
            {
                int begin = parent.childCount;
                float u = -8.85f;
                foreach (var id in new[] { "dept_shelf_cleaning", "dept_shelf_cleaning_b", "dept_mop_station", "dept_shelf_cleaning" })
                {
                    float w = Wid(id); u += w / 2;
                    Shelf(id, u, Dep(id) / 2 + (id == "dept_mop_station" ? 0.08f : 0.02f), ToDoor);
                    u += w / 2 + 0.12f;
                }
                Rug(-8.3f, -1.7f, 2.9f, 6.1f, "Beige");
                Put("dept_display_counter", -6.6f, 4.4f, ToDoor, 0, 1f, true, 0.98f);
                float top = DpF("dept_display_counter", "top", 0.9f);
                OnTop("dept_basket", -7.2f, 4.35f, top, 10);
                OnTop("dept_trailing_plant", -6.55f, 4.4f, top, 0, 0.95f);
                OnTop("dept_soap_brush", -5.95f, 4.6f, top, 25); OnTop("dept_soap_brush", -5.85f, 4.2f, top, -10);
                Put("dept_oval_counter", -3.4f, 4.5f, ToDoor, 0, 1f, true, 0.95f);
                float otop = DpF("dept_oval_counter", "top", 1.0f);
                OnTop("dept_pot_white_daisies", -3.0f, 4.5f, otop, 0, 0.75f);
                OnTop("dept_basket", -3.85f, 4.5f, otop, -15, 0.8f);
                OnTop("dept_soap_brush", -2.5f, 4.55f, otop, 40);
                Put("dept_mop", -1.45f, 1.0f, -25, 0, 1f, true, 0.5f);
                // a double-sided gondola towards the middle of the floor: jugs and sprays facing the section, cloths and baskets
                // facing the grocery island
                foreach (var (gu, front, back) in new[] { (-7.0f, "dept_shelf_cleaning", "dept_shelf_cleaning_b"), (-5.15f, "dept_shelf_cleaning_b", "dept_shelf_cleaning") })
                {
                    Shelf(front, gu, 8.8f - Dep(front) / 2 + 0.03f, ToBack);
                    Shelf(back, gu, 8.8f + Dep(back) / 2 - 0.03f, ToDoor);
                }
                Put("dept_basket", -3.8f, 8.8f, 15, 0, 1f, true); Put("dept_basket", -3.8f, 8.8f, -10, 0.23f, 1f, false);
                Painting(P(-4.15f, 3.45f, 0.02f), Vector3.forward, 1.1f, 0.7f, 1);
                Sign("cleaning", -5.0f, 2.9f, 2.95f, 0.72f, ToDoor, true, P(-5.0f, 2.75f, 0.3f));
                Pendant(-6.6f, 4.4f); Pendant(-3.4f, 4.5f);
                points["cleaning"] = DpShopPoint(parent, "cleaning", Wp(-5.0f, 1.0f, 6.3f));
                DpZone(parent, "cleaning", "cleaning", F, P(-5f, 0, 3.75f), new Vector3(8f, 3f, 7.5f), new[] { points["cleaning"] });
                Claim(begin, points["cleaning"]);
            }

            // ============================================================ Appliances: the back wall, u -1 .. 7.5
            {
                int begin = parent.childCount;
                float u = -0.85f;
                float washerW = Wid("dept_washer");
                var rangeUs = new List<float>();
                foreach (var id in new[] { "dept_washer", "dept_washer", "dept_shelf_towels", "dept_fridge", "dept_range", "dept_range", "dept_appliance_hutch", "dept_fridge" })
                {
                    float w = Wid(id); u += w / 2;
                    Shelf(id, u, Dep(id) / 2 + 0.03f, ToDoor);
                    if (id == "dept_range") rangeUs.Add(u);
                    if (id == "dept_appliance_hutch")
                    {
                        var sh = new[] { 0.94f, 1.47f };
                        OnTop("dept_coffee_maker", u - 0.45f, Dep(id) / 2 + 0.05f, sh[0], 0); OnTop("dept_coffee_maker", u + 0.4f, Dep(id) / 2 + 0.05f, sh[0], 0);
                        OnTop("dept_kettle", u - 0.5f, Dep(id) / 2 + 0.05f, sh[1], 0); OnTop("dept_toaster", u, Dep(id) / 2 + 0.05f, sh[1], 0); OnTop("dept_blender", u + 0.5f, Dep(id) / 2 + 0.05f, sh[1], 0);
                    }
                    u += w / 2 + (id == "dept_range" ? 0.02f : 0.07f);
                }
                float wu = -0.85f + washerW + 0.035f;
                Put("dept_upper_cabinet", wu, 0.0f, ToDoor, 1.6f, 1f, false);
                if (rangeUs.Count == 2) Put("dept_hood", (rangeUs[0] + rangeUs[1]) / 2, 0.0f, ToDoor, 1.85f, 1f, false);
                Put("dept_display_counter", 1.4f, 4.6f, ToDoor, 0, 1f, true, 0.98f);
                Put("dept_display_counter", 5.4f, 4.6f, ToDoor, 0, 1f, true, 0.98f);
                float top = DpF("dept_display_counter", "top", 0.9f);
                OnTop("dept_stand_mixer", 0.75f, 4.6f, top, 20); OnTop("dept_air_fryer", 1.4f, 4.65f, top, 0); OnTop("dept_toaster", 2.0f, 4.65f, top, -15);
                OnTop("dept_microwave", 4.8f, 4.55f, top, 10); OnTop("dept_coffee_maker", 5.55f, 4.6f, top, 0); OnTop("dept_kettle", 6.1f, 4.7f, top, -20);
                OnTop("dept_blender", 2.25f, 4.4f, top, 0, 0.9f);
                // the floor models on a low platform before a cream screen, facing the grocery island
                LR(decor, -6.5f, -0.5f, 0f, 0.12f, -hd + 8.35f, -hd + 9.6f, H("#F7EBDA"));
                LR(decor, -6.5f, -0.5f, 0f, 2.1f, -hd + 8.25f, -hd + 8.38f, H("#FBF1E2"));
                LR(decor, -6.55f, -0.45f, 2.1f, 2.18f, -hd + 8.22f, -hd + 8.41f, H("#D9A462"));
                Wall(parent, F, P(3.5f, 1.05f, 8.95f), new Vector3(6.0f, 2.1f, 1.35f), "Floor model platform");
                { float fu2 = 1.1f; foreach (var id in new[] { "dept_fridge", "dept_range", "dept_washer", "dept_washer", "dept_fridge" }) { float w = Wid(id); fu2 += w / 2; Put(id, fu2, 8.45f + Dep(id) / 2, ToDoor, 0.12f, 1f, false); fu2 += w / 2 + 0.12f; } }
                Painting(P(1.3f, 3.45f, 0.02f), Vector3.forward, 1.2f, 0.75f, 2); Painting(P(6.1f, 3.45f, 0.02f), Vector3.forward, 1.2f, 0.75f, 3);
                Sign("appliances", 3.4f, 2.6f, 3.05f, 0.72f, ToDoor, true, P(3.7f, 2.9f, 0.3f));
                Pendant(1.4f, 4.6f); Pendant(5.4f, 4.6f);
                points["appliances"] = DpShopPoint(parent, "appliances", Wp(3.4f, 1.0f, 5.6f));
                DpZone(parent, "appliances", "appliances", F, P(3.25f, 0, 3.75f), new Vector3(8.5f, 3f, 7.5f), new[] { points["appliances"] });
                Claim(begin, points["appliances"]);
            }

            // ============================================================ Furniture: the right wall (u = +15), db 0 .. 21
            {
                int begin = parent.childCount;
                float wallU = hw;
                // the bedroom at the back: the bed against the back wall, nightstands and lamps, the glass cabinet in the corner
                float bedU = 11.2f, bedD = Dep("dept_bed"), bedW = Wid("dept_bed");
                Rug(bedU - 1.7f, bedU + 1.7f, 0.6f, bedD + 0.7f, "Sand");
                Put("dept_bed", bedU, bedD / 2 + 0.04f, ToDoor, 0, 1f, true, 0.95f);
                foreach (var s in new[] { -1f, 1f })
                {
                    float nu = bedU + s * (bedW / 2 + 0.33f);
                    Put("dept_nightstand", nu, 0.27f, ToDoor, 0, 1f, true);
                    OnTop("dept_table_lamp", nu, 0.27f, DpF("dept_nightstand", "top", 0.627f), 0, 0.8f);
                }
                Put("dept_glass_cabinet", 14.25f, Dep("dept_glass_cabinet") / 2 + 0.03f, ToDoor, 0, 1f, true);
                Put("dept_tree_pot", 8.55f, 0.6f, ToDoor, 0, 0.95f, true, 0.5f);
                Painting(P(bedU, 2.55f, 0.02f), Vector3.forward, 1.6f, 0.95f, 0);
                // the dining set
                float du = 11.0f, ddb = 6.9f;
                Rug(du - 2.0f, du + 2.0f, ddb - 1.8f, ddb + 1.8f, "Cream");
                Put("dept_dining_table", du, ddb, ToDoor, 0, 1f, true, 0.95f, 0.8f);
                foreach (var cu in new[] { -0.45f, 0.45f })
                {
                    Put("dept_dining_chair", du + cu, ddb + 0.75f, ToBack, 0, 1f, true, 0.7f);
                    Put("dept_dining_chair", du + cu, ddb - 0.75f, ToDoor, 0, 1f, true, 0.7f);
                }
                Put("dept_dining_chair", du - 1.15f, ddb, ToRight, 0, 1f, true, 0.7f); Put("dept_dining_chair", du + 1.15f, ddb, ToLeft, 0, 1f, true, 0.7f);
                Put("dept_sideboard", wallU - Dep("dept_sideboard") / 2 - 0.03f, ddb, ToLeft, 0, 1f, true);
                float sbTop = DpF("dept_sideboard", "top", 0.9f);
                OnTop("dept_vase_hydrangea", wallU - 0.3f, ddb - 0.35f, sbTop, ToLeft); OnTop("dept_table_lamp", wallU - 0.3f, ddb + 0.5f, sbTop, ToLeft, 0.85f);
                Painting(P(wallU - 0.02f, 2.4f, ddb), Vector3.right, 1.4f, 0.9f, 1);
                // the leather-sofa living room: the sofa against the wall, the trunk table, the green armchair and the pouf across
                float l1 = 12.1f;
                Rug(10.3f, 14.9f, l1 - 2.0f, l1 + 2.0f, "Cream");
                float sofaU = wallU - Dep("dept_leather_sofa") / 2 - 0.08f;
                Put("dept_leather_sofa", sofaU, l1, ToLeft, 0, 1f, true, 0.92f);
                float sofaFront = sofaU - Dep("dept_leather_sofa") / 2;
                Put("dept_chest_table", sofaFront - 0.55f - Dep("dept_chest_table") / 2, l1, ToLeft, 0, 1f, true);
                Put("dept_floor_lamp", wallU - 0.45f, l1 - 1.45f, 0, 0, 1f, true, 0.5f);
                Put("dept_side_table_round", wallU - 0.45f, l1 + 1.45f, 0, 0, 1f, true);
                OnTop("dept_table_lamp", wallU - 0.45f, l1 + 1.45f, DpF("dept_side_table_round", "top", 0.6f), 0, 0.85f);
                Put("dept_armchair", 11.0f, l1 - 1.0f, Face(1, 0.55f), 0, 1f, true, 0.85f);
                Put("dept_pouf", 11.15f, l1 + 1.05f, 0, 0, 1f, true, 0.9f);
                OnTop("dept_books", sofaFront - 0.55f - Dep("dept_chest_table") / 2, l1 + 0.15f, DpF("dept_chest_table", "top", 0.49f), ToLeft);
                Painting(P(wallU - 0.02f, 2.45f, l1), Vector3.right, 1.6f, 0.95f, 2);
                // bookcases on the wall between the living rooms and at the front corner, plants
                Shelf("dept_bookcase", wallU - Dep("dept_bookcase") / 2 - 0.02f, 15.1f, ToLeft);
                Put("dept_tree_pot", 14.35f, 21.2f, 0, 0, 1f, true, 0.5f);
                // the cream-sofa living room: sofa against the wall, the coffee table, the grey loveseat facing it, lamps
                float l2 = 18.3f;
                Rug(9.6f, 14.9f, l2 - 2.0f, l2 + 2.0f, "Cream");
                float csU = wallU - Dep("dept_cream_sofa") / 2 - 0.08f;
                Put("dept_cream_sofa", csU, l2, ToLeft, 0, 1f, true, 0.92f);
                float csFront = csU - Dep("dept_cream_sofa") / 2;
                float ctU = csFront - 0.5f - Dep("dept_coffee_table") / 2;
                Put("dept_coffee_table", ctU, l2, ToLeft, 0, 1f, true);
                OnTop("dept_vase_hydrangea", ctU, l2 - 0.25f, DpF("dept_coffee_table", "top", 0.46f), 0, 0.8f);
                OnTop("dept_books", ctU + 0.05f, l2 + 0.3f, DpF("dept_coffee_table", "top", 0.46f), ToLeft + 10);
                Put("dept_loveseat", ctU - 0.55f - Dep("dept_loveseat") / 2 - 0.35f, l2, ToRight, 0, 1f, true, 0.92f);
                foreach (var s in new[] { -1f, 1f })
                {
                    Put("dept_side_table_square", wallU - 0.42f, l2 + s * 1.45f, 0, 0, 1f, true);
                    OnTop(s < 0 ? "dept_table_lamp" : "dept_trailing_plant", wallU - 0.42f, l2 + s * 1.45f, DpF("dept_side_table_square", "top", 0.58f), ToLeft, s < 0 ? 0.85f : 0.8f);
                }
                Put("dept_floor_lamp", 9.8f, l2 + 1.6f, 0, 0, 1f, true, 0.5f);
                Painting(P(wallU - 0.02f, 2.45f, l2), Vector3.right, 1.6f, 0.95f, 3);
                Sign("furniture", 9.6f, 12.1f, 2.8f, 0.78f, null, true, P(11.6f, 2.3f, 12.1f));
                Pendant(11.0f, 6.9f); Pendant(12.6f, 12.1f); Pendant(12.2f, 18.3f); Pendant(11.2f, 2.2f);
                points["furniture"] = DpShopPoint(parent, "furniture", Wp(9.4f, 1.0f, 12.1f));
                DpZone(parent, "furniture", "furniture", F, P(11.25f, 0, 10.5f), new Vector3(7.5f, 3f, 21f), new[] { points["furniture"] });
                Claim(begin, points["furniture"]);
            }

            // ============================================================ Grocery / Food: the island in the middle
            {
                int begin = parent.childCount;
                float gdb = 13.3f;
                Rug(-3.8f, 3.8f, gdb - 2.6f, gdb + 2.6f, "Olive");
                Put("dept_produce_stand", 0, gdb, ToDoor, 0, 1f, true, 0.97f, 1.0f);
                float sd = Dep("dept_produce_stand");
                // the gondola of jars and boxes behind the stand, facing the back aisle
                foreach (var gu in new[] { -0.93f, 0.93f }) Shelf("dept_shelf_grocery", gu, gdb - sd / 2 - 0.55f - Dep("dept_shelf_grocery") / 2, ToBack);
                // the curved shelves wrapping the front corners
                Put("dept_curved_shelf", -1.95f, gdb + 0.05f, 0f, 0, 1f, false);
                Put("dept_curved_shelf", 1.95f, gdb + 0.05f, -90f, 0, 1f, false);
                foreach (var s in new[] { -1f, 1f })
                    for (int k = 0; k < 3; k++)
                    {
                        float a = (k + 0.5f) / 3f * Mathf.PI / 2; float rr = 1.28f;
                        float cu = s * 1.95f + s * Mathf.Sin(a) * rr, cdb = gdb + 0.05f + Mathf.Cos(a) * rr;
                        Wall(parent, F, P(cu, 0.52f, cdb), new Vector3(0.62f, 1.05f, 0.62f), "Curved shelf");
                    }
                float ctop = DpF("dept_curved_shelf", "top", 1.07f);
                OnTop("dept_cookies", -1.95f - 0.95f, gdb + 0.85f, ctop, Face(-1, 1));
                OnTop("dept_kale", -1.95f - 0.4f, gdb + 1.3f, ctop, 0, 0.9f);
                OnTop("dept_bananas", 1.95f + 0.45f, gdb + 1.3f, ctop, 10);
                OnTop("dept_spinach", 1.95f + 1.05f, gdb + 0.75f, ctop, 0, 0.9f);
                OnTop("dept_grapes", -0.66f, gdb + 0.18f, 1.17f, 0, 0.95f);
                OnTop("dept_grapes", -0.42f, gdb - 0.05f, 1.26f, 30, 0.9f);
                Put("dept_baguettes", 3.3f, gdb - 0.5f, Face(-1, 1), 0, 1f, true, 0.7f);
                foreach (var (pu, pdb) in new[] { (-3.4f, gdb - 2.2f), (3.4f, gdb - 2.2f), (-3.4f, gdb + 2.2f), (3.4f, gdb + 2.2f) })
                    Put("dept_gold_planter", pu, pdb, 0, 0, 1f, true, 0.5f);
                // the sign on two posts behind the stand
                foreach (var s in new[] { -1f, 1f })
                {
                    LR(hung, -(s * 1.25f) - 0.07f, -(s * 1.25f) + 0.07f, 0f, 3.95f, -hd + gdb - sd / 2 - 0.18f, -hd + gdb - sd / 2 - 0.04f, H("#C98A4B"));
                    Wall(parent, F, P(s * 1.25f, 1.0f, gdb - sd / 2 - 0.11f), new Vector3(0.16f, 2f, 0.16f), "Sign post");
                }
                Sign("grocery", 0, gdb - sd / 2 - 0.2f, 2.35f, 0.82f, ToDoor, false, P(0, 2.2f, gdb - sd / 2 - 0.2f));
                Pendant(-1.6f, gdb + 1.5f); Pendant(1.6f, gdb + 1.5f);
                points["grocery"] = DpShopPoint(parent, "grocery", Wp(0, 1.0f, gdb + sd / 2 + 1.05f));
                DpZone(parent, "grocery", "grocery", F, P(0, 0, gdb), new Vector3(8f, 3f, 6.5f), new[] { points["grocery"] });
                Claim(begin, points["grocery"]);
            }

            // ============================================================ the entrance: checkout, baskets, plants, a mat
            {
                Put("dept_checkout", -4.6f, 18.9f, ToRight, 0, 1f, true, 0.95f);
                for (int k = 0; k < 3; k++) Put("dept_basket", -2.1f, 20.7f, 8 * k, k * 0.17f, 1f, k == 0, 0.9f);
                foreach (var s in new[] { -1f, 1f }) Put("dept_tree_pot", s * 2.05f, 21.35f, 0, 0, 0.95f, true, 0.5f);
                Rug(-1.1f, 1.1f, 20.4f, 21.6f, "Beige");
                // featured displays by the entrance: small appliances and plants on a counter, flowers on a round table
                Put("dept_display_counter", 4.6f, 19.4f, ToDoor, 0, 1f, true, 0.98f);
                OnTop("dept_kettle", 3.95f, 19.45f, 0.9f, 0); OnTop("dept_toaster", 4.45f, 19.45f, 0.9f, 10); OnTop("dept_trailing_plant", 5.0f, 19.4f, 0.9f, 0, 0.9f); OnTop("dept_coffee_maker", 5.45f, 19.45f, 0.9f, -10);
                Put("dept_round_display", -7.0f, 16.6f, 20, 0, 1f, true, 0.85f);
                OnTop("dept_pot_pink", -7.0f, 16.6f, DpF("dept_round_display", "top", 0.86f), 0, 1.0f);
                // display benches under the front windows (from inside): flowers on the left, a lamp and a pouf on the right
                foreach (var s in new[] { -1f, 1f })
                {
                    float cu = s * 5f;
                    LR(decor, -(cu + 1.9f), -(cu - 1.9f), 0f, 0.45f, hd - 0.75f, hd - 0.1f, H("#D9A462"));
                    LR(decor, -(cu + 1.95f), -(cu - 1.95f), 0.45f, 0.5f, hd - 0.8f, hd - 0.05f, H("#E6B877"));
                    Wall(parent, F, P(cu, 0.25f, 2 * hd - 0.43f), new Vector3(3.9f, 0.5f, 0.75f), "Window bench");
                    if (s < 0) { OnTop("dept_pot_daisies", cu - 1.2f, 2 * hd - 0.45f, 0.5f, ToBack); OnTop("dept_pot_purple", cu - 0.4f, 2 * hd - 0.45f, 0.5f, ToBack); OnTop("dept_watering_can", cu + 0.4f, 2 * hd - 0.45f, 0.5f, ToBack + 30); OnTop("dept_pot_pink", cu + 1.2f, 2 * hd - 0.45f, 0.5f, ToBack); }
                    else { OnTop("dept_stand_mixer", cu - 1.2f, 2 * hd - 0.45f, 0.5f, ToBack); OnTop("dept_trailing_plant", cu - 0.35f, 2 * hd - 0.45f, 0.5f, ToBack); OnTop("dept_kettle", cu + 0.45f, 2 * hd - 0.45f, 0.5f, ToBack); OnTop("dept_vase_hydrangea", cu + 1.2f, 2 * hd - 0.45f, 0.5f, ToBack); }
                }
                Painting(P(-3.6f, 3.55f, 2 * hd - 0.02f), Vector3.back, 1.4f, 0.9f, 2);
                Pendant(0, 18.6f); Pendant(-4.6f, 18.9f, 1.0f);
                DpZone(parent, "entrance", "", F, P(0, 0, 2 * hd - 1.2f), new Vector3(4f, 3f, 2.4f), Enumerable.Empty<SidInteractable>());
            }

            // ---- downlights over the aisles; fill lights for the big floor
            foreach (var db in new[] { 2.2f, 7.0f, 12.0f, 16.8f, 20.8f })
                foreach (var u in new[] { -13.2f, -6.0f, 0f, 6.0f, 13.2f })
                    if (!(Mathf.Abs(u) < 0.1f && db > 11f && db < 15f)) Down(u, db);
            foreach (var (fu, fdb) in new[] { (-10f, 5f), (0f, 5f), (10f, 5f), (-10f, 16f), (0f, 17f), (10f, 16f) })
                CLight(parent, "Fill light", Wp(fu, h - 0.6f, fdb), new Color(1f, 0.86f, 0.68f), 13f, 0.32f);

            // ---- rugs (textured cards on the floor)
            foreach (var rg in rugs)
            {
                var c = Card(parent, "Rug", Wp((rg.u0 + rg.u1) / 2, 0.012f, (rg.db0 + rg.db1) / 2), rot * Vector3.up, rot * Vector3.forward, rg.u1 - rg.u0, rg.db1 - rg.db0, dpRugs[rg.mat]);
                c.receiveShadows = true;
            }
            Emit(decor, "Department store decor", parent, F);
            DpCutAway(Emit(frontDecor, "Department store door wall decor", parent, F));
            DpCutAway(Emit(hung, "Department store sign rods", parent, F));
            DpLog.Add("room: points " + string.Join(", ", points.Select(kv => kv.Key + " at " + parent.InverseTransformPoint(kv.Value.transform.position).ToString("F1")))
                + ", lights " + parent.GetComponentsInChildren<Light>(true).Length + ", models " + parent.GetComponentsInChildren<MeshFilter>(true).Length);
        }
    }
}
