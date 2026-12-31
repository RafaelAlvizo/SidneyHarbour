using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Where a piece would go: a pose in the home's interior frame (metres, yaw in degrees), how it is
    /// mounted, and the table it stands on or the wall it hangs on.</summary>
    public struct SidPose
    {
        public Vector3 pos; public float yaw;
        public string mount;                 // floor | rug | wall | surface
        public SidFurniture host;            // surface: what it stands on
        public int wall;                     // wall: index into layout.walls (-1 = none)
        public bool Same(SidPose o) => (pos - o.pos).sqrMagnitude < 1e-6f && Mathf.Abs(Mathf.DeltaAngle(yaw, o.yaw)) < 0.01f && mount == o.mount && host == o.host && wall == o.wall;
    }

    /// <summary>Decorating geometry and the rules a pose must pass, all in the interior frame of a
    /// SidHomeContext so the cottage and plot houses behave the same: a fine grid with snaps (flush to walls and to
    /// the furniture beside it, in line with what is near, the middle of a room, a wall or a table), wall and
    /// table-top targets, and validity (inside a room, through no wall, out of doorways and walkways, not
    /// into other furniture, under the ceiling, never cutting a room or a bed / stove / sink off from the
    /// front door).
    /// SH-099: what stands on what, what bumps into what and what fits over what use the pieces' real shapes
    /// (SidDecorShapes), not one hand-typed rectangle and the bounding boxes: every table, dresser, shelf board and
    /// counter holds things, a chair slides under a table, a picture hangs right over a dresser.  A spot that doesn't
    /// quite work slides to the nearest one that does (Settle).</summary>
    public static class SidDecorPlacement
    {
        public const float Gap = 0.01f;              // flush pieces stop this far from a wall
        const float Shrink = 0.012f;                 // footprints may touch (flush) without counting as overlap
        static readonly Collider[] hits = new Collider[48];
        static readonly Vector2[] poly = new Vector2[4], other = new Vector2[4];
        public static int Mask => ~((1 << 2) | (1 << 4) | (1 << 8));    // not IgnoreRaycast, Water, shore walls

        // ------------------------------------------------------------ footprint maths
        public static Vector2 Rot(float x, float z, float yaw)
        {
            float a = yaw * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector2(x * c + z * s, -x * s + z * c);
        }
        /// <summary>The four footprint corners in the frame (x, z) of a model box at a pose, shrunk by sh.</summary>
        public static void Corners(Bounds b, Vector3 pos, float yaw, float sh, Vector2[] o)
        {
            float x0 = b.min.x + sh, x1 = b.max.x - sh, z0 = b.min.z + sh, z1 = b.max.z - sh;
            if (x1 < x0) x0 = x1 = b.center.x; if (z1 < z0) z0 = z1 = b.center.z;
            var p = new Vector2(pos.x, pos.z);
            o[0] = p + Rot(x0, z0, yaw); o[1] = p + Rot(x1, z0, yaw); o[2] = p + Rot(x1, z1, yaw); o[3] = p + Rot(x0, z1, yaw);
        }
        static void RectPoly(Rect r, Vector2[] o) { o[0] = new Vector2(r.xMin, r.yMin); o[1] = new Vector2(r.xMax, r.yMin); o[2] = new Vector2(r.xMax, r.yMax); o[3] = new Vector2(r.xMin, r.yMax); }
        /// <summary>Separating-axis test for two convex quads (touching does not count).</summary>
        public static bool Overlap(Vector2[] a, Vector2[] b)
        {
            return !Separated(a, a, b) && !Separated(b, a, b);
        }
        static bool Separated(Vector2[] edges, Vector2[] a, Vector2[] b)
        {
            for (int i = 0; i < 4; i++)
            {
                var e = edges[(i + 1) % 4] - edges[i]; var n = new Vector2(-e.y, e.x);
                if (n.sqrMagnitude < 1e-10f) continue;
                float amin = float.MaxValue, amax = float.MinValue, bmin = float.MaxValue, bmax = float.MinValue;
                for (int k = 0; k < 4; k++) { float d = Vector2.Dot(n, a[k]); amin = Mathf.Min(amin, d); amax = Mathf.Max(amax, d); d = Vector2.Dot(n, b[k]); bmin = Mathf.Min(bmin, d); bmax = Mathf.Max(bmax, d); }
                if (amax <= bmin + 1e-6f || bmax <= amin + 1e-6f) return true;
            }
            return false;
        }
        static bool InPoly(Vector2 p, Vector2[] q)
        {
            bool pos = false, neg = false;
            for (int i = 0; i < 4; i++)
            {
                var a = q[i]; var b = q[(i + 1) % 4];
                float c = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                if (c > 1e-7f) pos = true; else if (c < -1e-7f) neg = true; else return false;
                if (pos && neg) return false;
            }
            return true;
        }
        static bool SegSeg(Vector2 p, Vector2 p2, Vector2 q, Vector2 q2)
        {
            var r = p2 - p; var s = q2 - q; float den = r.x * s.y - r.y * s.x;
            if (Mathf.Abs(den) < 1e-9f) return false;
            var qp = q - p; float t = (qp.x * s.y - qp.y * s.x) / den, u = (qp.x * r.y - qp.y * r.x) / den;
            return t > 0 && t < 1 && u > 0 && u < 1;
        }
        /// <summary>Does the wall face a-b pass through the quad?</summary>
        public static bool Crosses(Vector2 a, Vector2 b, Vector2[] q)
        {
            if (InPoly(a, q) || InPoly(b, q)) return true;
            for (int i = 0; i < 4; i++) if (SegSeg(a, b, q[i], q[(i + 1) % 4])) return true;
            return false;
        }
        public static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);
        internal static Vector2 Dir(SidWallSeg w) { var d = w.b - w.a; float l = d.magnitude; return l > 1e-5f ? d / l : Vector2.right; }
        /// <summary>Yaw that turns a piece's front (+z) to face along n.</summary>
        public static float YawOf(Vector2 n) => Mathf.Atan2(n.x, n.y) * Mathf.Rad2Deg;

        // ------------------------------------------------------------ targets
        public static bool FloorPoint(SidHomeContext ctx, Ray worldRay, float height, out Vector3 local)
        {
            var o = ctx.frame.InverseTransformPoint(worldRay.origin); var d = ctx.frame.InverseTransformDirection(worldRay.direction);
            local = Vector3.zero;
            if (d.y > -1e-4f) return false;
            float t = (height - o.y) / d.y; if (t < 0 || t > 200) return false;
            local = o + d * t; return true;
        }

        /// <summary>What the last pose snapped to, in words ("In line with the sofa"), or null.</summary>
        public static string Snapped { get; private set; }

        /// <summary>Floor pose with its footprint centred on the cursor: a 10 cm grid (2 cm in fine mode), its edges pulled
        /// flush to walls and to the piece beside it, or in line with it; rugs and hanging lamps find the middle of the
        /// room and of the table or seat they belong to.</summary>
        public static SidPose FloorPose(SidHomeContext ctx, Vector3 point, Bounds b, float yaw, bool fine, bool rug, bool hangs = false, SidFurniture self = null, List<SidFurniture> carried = null)
        {
            Snapped = null;
            var c = Rot(b.center.x, b.center.z, yaw);
            float g = fine ? 0.02f : 0.1f;
            // the grid is for the footprint's middle, so a turned piece keeps its place
            var p = new Vector3(Mathf.Round(point.x / g) * g - c.x, 0, Mathf.Round(point.z / g) * g - c.y);
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, Mathf.Round(yaw / 90) * 90)) < 0.5f)
            {
                bool x = false, z = false;
                if (!hangs) EdgeSnap(ctx, b, ref p, yaw, fine ? 0.05f : rug ? 0.12f : 0.3f, out x, out z);
                if (!fine) Magnets(ctx, b, ref p, yaw, rug, hangs, self, carried, x, z);
            }
            return new SidPose { pos = p, yaw = yaw, mount = rug ? "rug" : "floor", wall = -1 };
        }

        static void Box2(Bounds b, Vector3 p, float yaw, out float x0, out float x1, out float z0, out float z1)
        {
            Corners(b, p, yaw, 0, other);
            x0 = Mathf.Min(Mathf.Min(other[0].x, other[1].x), Mathf.Min(other[2].x, other[3].x)); x1 = Mathf.Max(Mathf.Max(other[0].x, other[1].x), Mathf.Max(other[2].x, other[3].x));
            z0 = Mathf.Min(Mathf.Min(other[0].y, other[1].y), Mathf.Min(other[2].y, other[3].y)); z1 = Mathf.Max(Mathf.Max(other[0].y, other[1].y), Mathf.Max(other[2].y, other[3].y));
        }

        /// <summary>Slide a footprint the last few centimetres: flush against the piece beside it, in line with it (edges or
        /// middles), or onto the middle of the room.  An axis a wall already holds stays put.</summary>
        static void Magnets(SidHomeContext ctx, Bounds b, ref Vector3 p, float yaw, bool rug, bool hangs, SidFurniture self, List<SidFurniture> carried, bool heldX, bool heldZ)
        {
            Box2(b, p, yaw, out float x0, out float x1, out float z0, out float z1);
            float mx = (x0 + x1) / 2, mz = (z0 + z1) / 2, bestX = float.MaxValue, bestZ = float.MaxValue, dx = 0, dz = 0; string sx = null, sz = null;
            void X(float d, float reach, string say) { float a = Mathf.Abs(d); if (!heldX && a <= reach && a < bestX) { bestX = a; dx = d; sx = say; } }
            void Z(float d, float reach, string say) { float a = Mathf.Abs(d); if (!heldZ && a <= reach && a < bestZ) { bestZ = a; dz = d; sz = say; } }
            bool low = rug || hangs;
            if (low)
            {
                foreach (var r in ctx.layout.rooms)
                {
                    if (!r.Contains(new Vector2(mx, mz))) continue;
                    X(r.center.x - mx, 0.2f, "Middle of the room"); Z(r.center.y - mz, 0.2f, "Middle of the room");
                    break;
                }
            }
            foreach (var f in SidHome.Pieces)
            {
                if (!f || f.home != ctx || f == self || f.mount == "wall" || f.mount == "surface" || carried != null && carried.Contains(f)) continue;
                var it = f.Item; if (it == null) continue;
                bool fRug = f.mount == "rug";
                if (it.hangs || fRug != rug && !low || hangs && fRug) continue;
                float turn = Mathf.Abs(Mathf.DeltaAngle(f.lyaw, Mathf.Round(f.lyaw / 90) * 90));
                Box2(f.bounds, f.lpos, f.lyaw, out float a0, out float a1, out float c0, out float c1);
                float ax = (a0 + a1) / 2, az = (c0 + c1) / 2;
                if (low && !fRug)
                {   // over or under what it belongs with
                    if (mx > a0 - 0.2f && mx < a1 + 0.2f && mz > c0 - 0.2f && mz < c1 + 0.2f) { string w = (hangs ? "Over the middle of the " : "Under the middle of the ") + Lower(it.name); X(ax - mx, 0.15f, w); Z(az - mz, 0.15f, w); }
                    continue;
                }
                if (turn > 0.5f) continue;
                bool besideZ = z1 > c0 + 0.02f && z0 < c1 - 0.02f, besideX = x1 > a0 + 0.02f && x0 < a1 - 0.02f;
                string beside = "Beside the " + Lower(it.name), line = "In line with the " + Lower(it.name);
                if (besideZ) { X(a1 + Gap - x0, 0.1f, beside); X(a0 - Gap - x1, 0.1f, beside); }
                if (besideX) { Z(c1 + Gap - z0, 0.1f, beside); Z(c0 - Gap - z1, 0.1f, beside); }
                // in line: only with what is close by across the other way
                float gapX = Mathf.Max(0, Mathf.Max(a0 - x1, x0 - a1)), gapZ = Mathf.Max(0, Mathf.Max(c0 - z1, z0 - c1));
                if (gapZ > 0 && gapZ < 1.2f || besideX && gapX <= 0 && !besideZ) { X(ax - mx, 0.075f, line); X(a0 - x0, 0.05f, line); X(a1 - x1, 0.05f, line); }
                if (gapX > 0 && gapX < 1.2f || besideZ && gapZ <= 0 && !besideX) { Z(az - mz, 0.075f, line); Z(c0 - z0, 0.05f, line); Z(c1 - z1, 0.05f, line); }
            }
            p.x += dx; p.z += dz;
            Snapped = sx ?? sz;
        }

        /// <summary>Slide an axis-aligned footprint so the side nearest a wall sits flush against it.</summary>
        static void EdgeSnap(SidHomeContext ctx, Bounds b, ref Vector3 p, float yaw, float reach, out bool onX, out bool onZ)
        {
            Corners(b, p, yaw, 0, poly);
            float x0 = Mathf.Min(poly[0].x, poly[2].x), x1 = Mathf.Max(poly[0].x, poly[2].x), z0 = Mathf.Min(poly[0].y, poly[2].y), z1 = Mathf.Max(poly[0].y, poly[2].y);
            float bestX = reach, bestZ = reach, dx = 0, dz = 0; onX = onZ = false;
            var walls = ctx.layout.walls;
            for (int i = 0; i < walls.Count; i++)
            {
                var w = walls[i]; var n = w.inward;
                if (Mathf.Abs(n.x) > 0.99f)
                {
                    float face = w.a.x, lo = Mathf.Min(w.a.y, w.b.y), hi = Mathf.Max(w.a.y, w.b.y);
                    if (z1 <= lo + 0.05f || z0 >= hi - 0.05f) continue;           // not alongside this wall
                    float want = n.x > 0 ? face + Gap - x0 : face - Gap - x1;      // move so the near edge is flush
                    if (Mathf.Abs(want) < bestX && (n.x > 0 ? x0 > face - 0.3f : x1 < face + 0.3f)) { bestX = Mathf.Abs(want); dx = want; onX = true; }
                }
                else if (Mathf.Abs(n.y) > 0.99f)
                {
                    float face = w.a.y, lo = Mathf.Min(w.a.x, w.b.x), hi = Mathf.Max(w.a.x, w.b.x);
                    if (x1 <= lo + 0.05f || x0 >= hi - 0.05f) continue;
                    float want = n.y > 0 ? face + Gap - z0 : face - Gap - z1;
                    if (Mathf.Abs(want) < bestZ && (n.y > 0 ? z0 > face - 0.3f : z1 < face + 0.3f)) { bestZ = Mathf.Abs(want); dz = want; onZ = true; }
                }
            }
            p.x += dx; p.z += dz;
        }

        /// <summary>The yaw that puts a piece's back to the wall its footprint would touch at this point (a new sofa, bed or
        /// dresser turns itself round), or null away from the walls.</summary>
        public static float? BackToWall(SidHomeContext ctx, Vector3 point, Bounds b)
        {
            var at = XZ(point); float best = b.size.z / 2 + 0.35f; float? yaw = null;
            foreach (var w in ctx.layout.walls)
            {
                if (Mathf.Abs(w.inward.x) < 0.99f && Mathf.Abs(w.inward.y) < 0.99f) continue;
                var u = Dir(w); float s = Vector2.Dot(at - w.a, u), d = Vector2.Dot(at - w.a, w.inward);
                if (s < 0 || s > w.Length || d < -0.2f || d >= best) continue;
                best = d; yaw = YawOf(w.inward);
            }
            return yaw;
        }

        // ------------------------------------------------------------ walls
        /// <summary>The wall face a cursor ray points at (the nearest one the camera looks at): its index, how far along it
        /// and how high.  floor = it pointed at the floor near the wall, not at the wall itself.</summary>
        public static bool WallPoint(SidHomeContext ctx, Ray worldRay, out int wall, out float along, out float up, out bool floor)
        {
            wall = -1; along = up = 0; floor = false;
            var L = ctx.layout; if (!L) return false;
            var o = ctx.frame.InverseTransformPoint(worldRay.origin); var d = ctx.frame.InverseTransformDirection(worldRay.direction);
            var o2 = new Vector2(o.x, o.z); var d2 = new Vector2(d.x, d.z); float bestT = float.MaxValue;
            for (int i = 0; i < L.walls.Count; i++)
            {
                var w = L.walls[i]; var n = w.inward;
                if (Vector2.Dot(o2 - w.a, n) <= 0.02f) continue;        // we are behind this face (it is cut away)
                float dn = Vector2.Dot(d2, n); if (dn > -1e-4f) continue;
                float t = Vector2.Dot(w.a - o2, n) / dn; if (t <= 0 || t >= bestT) continue;
                var h = o + d * t; var u = Dir(w); float s = Vector2.Dot(new Vector2(h.x, h.z) - w.a, u);
                if (s < -0.1f || s > w.Length + 0.1f || h.y < -0.1f || h.y > (w.height > 0 ? w.height : L.ceiling) + 0.3f) continue;
                if (!SidRoomView.Allows(ctx, new Vector3(h.x + n.x * 0.2f, 0, h.z + n.y * 0.2f))) continue;      // a wall of a room that isn't shown
                wall = i; bestT = t; along = s; up = h.y;
            }
            if (wall >= 0) return true;
            // nothing under the cursor: the wall nearest to where it points on the floor
            if (!FloorPoint(ctx, worldRay, 0, out var fp)) return false;
            float bestD = 2.5f; floor = true;
            for (int i = 0; i < L.walls.Count; i++)
            {
                var w = L.walls[i]; var u = Dir(w);
                if (Vector2.Dot(o2 - w.a, w.inward) <= 0.02f) continue;
                float s = Mathf.Clamp(Vector2.Dot(XZ(fp) - w.a, u), 0, w.Length); var at = w.a + u * s + w.inward * 0.2f;
                float dd = Vector2.Distance(XZ(fp), w.a + u * s);
                if (dd < bestD && SidRoomView.Allows(ctx, new Vector3(at.x, 0, at.y))) { bestD = dd; wall = i; along = s; up = 1.5f; }
            }
            return wall >= 0;
        }

        /// <summary>Which wall a hung piece hangs on: the one it is flat against and faces away from (-1 = none).</summary>
        public static int WallOf(SidHomeContext ctx, Vector3 pos, float yaw)
        {
            var L = ctx != null ? ctx.layout : null; if (!L) return -1;
            var face = Rot(0, 1, yaw); var at = XZ(pos); int best = -1; float bd = 0.6f;
            for (int i = 0; i < L.walls.Count; i++)
            {
                var w = L.walls[i]; if (Vector2.Dot(w.inward, face) < 0.9f) continue;
                var u = Dir(w); float s = Vector2.Dot(at - w.a, u);
                float d = Mathf.Abs(Vector2.Dot(at - w.a, w.inward)) + Mathf.Max(0, Mathf.Max(-s, s - w.Length));
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>Wall pose: where the cursor points on the wall, its back flush on the face.  It finds the middle of the wall,
        /// the middle of the furniture under it, the usual hanging height and the pictures beside it; fine mode (Ctrl)
        /// goes exactly where you point.  grab = where you took hold of it (to its right, up).</summary>
        public static bool WallPose(SidHomeContext ctx, Ray worldRay, Bounds b, float wallY, bool fine, out SidPose pose, Vector2 grab = default, bool cabinet = false, SidFurniture self = null)
        {
            pose = new SidPose { mount = "wall", wall = -1 }; Snapped = null;
            if (!WallPoint(ctx, worldRay, out int best, out float bestS, out float bestY, out bool floor)) return false;
            var L = ctx.layout; var wall = L.walls[best]; var dir = Dir(wall);
            float yaw = YawOf(wall.inward), sign = WallSign(yaw, dir), ceil = wall.height > 0 ? wall.height : L.ceiling;
            float lo = sign > 0 ? b.min.x : -b.max.x, hi = sign > 0 ? b.max.x : -b.min.x, half = (hi - lo) / 2, off = (hi + lo) / 2;
            // the middle of the piece, along the wall and up it
            float s = bestS + grab.x * sign, y = floor ? wallY + b.center.y : bestY + grab.y;
            float home = wallY + b.center.y;
            string sayS = null, sayY = null;
            if (fine) { s = Mathf.Round(s / 0.01f) * 0.01f; y = Mathf.Round(y / 0.01f) * 0.01f; }
            else
            {
                float bs = 0.1f, by = cabinet ? 0.3f : 0.1f, ds = 0, dy = 0;
                void S(float to, string say, float pull = 0) { float a = Mathf.Abs(to - s); if (a >= 0.1f) return; a -= pull; if (a < bs) { bs = a; ds = to - s; sayS = say; } }
                void Y(float to, string say) { float a = Mathf.Abs(to - y); if (a < by) { by = a; dy = to - y; sayY = say; } }
                S(wall.Length / 2, "Middle of the wall");
                Y(home, null);
                foreach (var f in SidHome.Pieces)
                {
                    if (!f || f.home != ctx || f == self || f.mount == "rug" || f.mount == "surface" || f.Item == null || f.Item.hangs) continue;
                    if (f.mount == "wall")
                    {
                        if (WallOf(ctx, f.lpos, f.lyaw) != best) continue;
                        WallSpan(f.bounds, f.lpos, f.lyaw, wall, out float a, out float c); string line = "In line with the " + Lower(f.Item.name);
                        float fy0 = f.lpos.y + f.bounds.min.y, fy1 = f.lpos.y + f.bounds.max.y, h = b.size.y / 2;
                        S((a + c) / 2, line); S(a + half, line); S(c - half, line);
                        S(a - 0.05f - half, "Beside the " + Lower(f.Item.name)); S(c + 0.05f + half, "Beside the " + Lower(f.Item.name));
                        Y((fy0 + fy1) / 2, line); Y(fy0 + h, line); Y(fy1 - h, line);
                    }
                    else
                    {
                        // what stands against this wall: hang it over the middle
                        if (f.bounds.size.x < 0.4f) continue;
                        var m = Rot(f.bounds.center.x, f.bounds.center.z, f.lyaw); var at = new Vector2(f.lpos.x + m.x, f.lpos.z + m.y);
                        float dist = Vector2.Dot(at - wall.a, wall.inward); if (dist < 0 || dist > 0.9f) continue;
                        float fs = Vector2.Dot(at - wall.a, dir); if (fs > 0 && fs < wall.Length) S(fs, "Over the middle of the " + Lower(f.Item.name), 0.05f);      // (rather than the middle of the wall, a hand away)
                    }
                }
                s = ds != 0 || sayS != null ? s + ds : Mathf.Round(s / 0.05f) * 0.05f;
                bool snappedY = by < (cabinet ? 0.3f : 0.1f); y = snappedY ? y + dy : Mathf.Round(y / 0.05f) * 0.05f;
            }
            // keep the whole piece on this stretch of wall, off the skirting and under the ceiling
            float s0 = half + 0.02f, s1 = wall.Length - half - 0.02f; s = s1 >= s0 ? Mathf.Clamp(s, s0, s1) : wall.Length / 2;
            float y0 = 0.15f + b.size.y / 2, y1 = ceil - 0.04f - b.size.y / 2; y = y1 >= y0 ? Mathf.Clamp(y, y0, y1) : home;
            Snapped = sayS ?? sayY;
            PutOnWall(ref pose, wall, best, s - off, y - b.center.y, b);
            return true;
        }
        /// <summary>+1 when a piece facing off the wall has its right-hand side towards the wall's far end, else -1.</summary>
        internal static float WallSign(float yaw, Vector2 dir) => Vector2.Dot(Rot(1, 0, yaw), dir) >= 0 ? 1 : -1;
        /// <summary>A hung piece's stretch of its wall (from, to: metres along it).</summary>
        public static void WallSpan(Bounds b, Vector3 pos, float yaw, SidWallSeg w, out float from, out float to)
        {
            var dir = Dir(w); float sign = WallSign(yaw, dir), s = Vector2.Dot(XZ(pos) - w.a, dir);
            from = s + (sign > 0 ? b.min.x : -b.max.x); to = s + (sign > 0 ? b.max.x : -b.min.x);
        }
        static void PutOnWall(ref SidPose pose, SidWallSeg wall, int index, float pivotAlong, float pivotY, Bounds b)
        {
            var at = wall.a + Dir(wall) * pivotAlong + wall.inward * (Gap * 0.5f - b.min.z);
            pose.pos = new Vector3(at.x, pivotY, at.y); pose.yaw = YawOf(wall.inward); pose.wall = index; pose.mount = "wall";
        }

        // ------------------------------------------------------------ tops: what stands on what
        static readonly Dictionary<string, List<SidDecorTop>> topsOf = new Dictionary<string, List<SidDecorTop>>();
        static readonly List<SidDecorTop> noTops = new List<SidDecorTop>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { topsOf.Clear(); Snapped = null; }

        /// <summary>Every flat place on a piece that things can stand on, the main one first: measured from the model, or the
        /// catalogue's one rectangle for a piece without measurements.</summary>
        public static List<SidDecorTop> TopsOf(SidItem it)
        {
            if (it == null) return noTops;
            if (topsOf.TryGetValue(it.id, out var list)) return list;
            list = new List<SidDecorTop>();
            var shape = SidDecorShapes.Get(it.id); if (shape != null) list.AddRange(shape.tops);
            else if (it.IsHost)
            {
                var r = it.surfaceRect;
                var t = new SidDecorTop { y = it.surfaceTop, x0 = r.xMin, z0 = r.yMin, nx = Mathf.Max(1, Mathf.RoundToInt(r.width / SidDecorTop.Cell)), nz = Mathf.Max(1, Mathf.RoundToInt(r.height / SidDecorTop.Cell)) };
                t.cells = new byte[t.nx * t.nz];
                for (int k = 0; k < t.nz; k++)
                    for (int i = 0; i < t.nx; i++)
                        t.cells[k * t.nx + i] = (byte)(it.clutter.width > 0 && it.clutter.Contains(new Vector2(t.x0 + (i + 0.5f) * SidDecorTop.Cell, t.z0 + (k + 0.5f) * SidDecorTop.Cell)) ? 0 : 255);
                list.Insert(0, t);
            }
            topsOf[it.id] = list;
            return list;
        }
        /// <summary>Can things stand on this piece?</summary>
        public static bool Holds(SidItem it) => TopsOf(it).Count > 0;
        /// <summary>The host's top at a height over its foot (null = none there).</summary>
        public static SidDecorTop TopAt(SidItem host, float y)
        {
            SidDecorTop best = null; float bd = 0.035f;
            foreach (var t in TopsOf(host)) { float d = Mathf.Abs(t.y - y); if (d < bd) { bd = d; best = t; } }
            return best;
        }

        /// <summary>What a piece stands on, by where it is (tops are not stored in the save): of two counters side by side, the
        /// one its middle is over.  Null for anything not standing on something.</summary>
        public static SidFurniture HostOf(SidFurniture piece)
        {
            if (!piece || piece.mount != "surface") return null;
            var c = Rot(piece.bounds.center.x, piece.bounds.center.z, piece.lyaw); var at = new Vector2(piece.lpos.x + c.x, piece.lpos.z + c.y);
            SidFurniture best = null; float bd = 0.1f;
            foreach (var f in SidHome.Pieces)
            {
                if (!f || f == piece || f.home != piece.home || f.mount == "rug") continue;
                var t = TopAt(f.Item, piece.lpos.y - f.lpos.y); if (t == null) continue;
                var l = Rot(at.x - f.lpos.x, at.y - f.lpos.z, -f.lyaw); var r = t.Rect;
                float d = Mathf.Max(Mathf.Max(r.xMin - l.x, l.x - r.xMax), Mathf.Max(r.yMin - l.y, l.y - r.yMax));
                if (d < bd) { bd = d; best = f; }
            }
            return best;
        }
        /// <summary>The piece standing on a host's top, if any.</summary>
        public static bool IsOn(SidFurniture piece, SidFurniture host) => host && piece && piece != host && HostOf(piece) == host;
        /// <summary>Everything a piece carries: what stands on it, and what stands on that (a plant on a microwave on a counter).</summary>
        public static void Riders(SidFurniture host, List<SidFurniture> into)
        {
            into.Clear(); if (!host) return;
            riderHosts.Clear();
            foreach (var f in SidHome.Pieces) if (f && f != host && f.home == host.home && f.mount == "surface") { var h = HostOf(f); if (h) riderHosts[f] = h; }
            bool more = true;
            while (more)
            {
                more = false;
                foreach (var kv in riderHosts) if (kv.Key != host && !into.Contains(kv.Key) && (kv.Value == host || into.Contains(kv.Value))) { into.Add(kv.Key); more = true; }
            }
        }
        static readonly Dictionary<SidFurniture, SidFurniture> riderHosts = new Dictionary<SidFurniture, SidFurniture>();

        /// <summary>Is there a table, shelf or counter in the room you are decorating?</summary>
        public static bool AnyTop(SidHomeContext ctx, SidFurniture self)
        {
            foreach (var f in SidHome.Pieces) if (f && f != self && f.home == ctx && Holds(f.Item) && SidRoomView.Allows(ctx, f.lpos)) return true;
            return false;
        }

        /// <summary>Table-top pose: the top under the cursor among this home's pieces (a table, a dresser, a shelf board you can
        /// see); pointing at the front or the side of such a piece means its nearest top.</summary>
        public static bool SurfacePose(SidHomeContext ctx, Ray worldRay, Bounds b, float yaw, bool fine, SidFurniture self, List<SidFurniture> carried, out SidPose pose, Vector2 grab = default)
        {
            pose = new SidPose { mount = "surface", wall = -1, yaw = yaw }; Snapped = null;
            var o = ctx.frame.InverseTransformPoint(worldRay.origin); var d = ctx.frame.InverseTransformDirection(worldRay.direction);
            if (d.y > -1e-4f) return false;
            SidFurniture best = null; SidDecorTop on = null; float bestT = float.MaxValue; Vector2 bestH = Vector2.zero;
            foreach (var f in SidHome.Pieces)
            {
                if (!f || f.home != ctx || f == self || carried != null && carried.Contains(f) || !SidRoomView.Allows(ctx, f.lpos)) continue;
                var tops = TopsOf(f.Item); if (tops.Count == 0) continue;
                var lo = Quaternion.Euler(0, -f.lyaw, 0) * (o - f.lpos); var ld = Quaternion.Euler(0, -f.lyaw, 0) * d;
                var shape = SidDecorShapes.Get(f.item);
                float body = shape != null ? SidDecorShapes.Raycast(shape, f.bounds, lo, ld) : float.PositiveInfinity;
                float highest = 0; foreach (var t in tops) highest = Mathf.Max(highest, t.y);
                SidDecorTop mine = null; float mineT = float.MaxValue; Vector2 mineH = Vector2.zero;
                foreach (var t in tops)
                {
                    float at = (t.y - lo.y) / ld.y; if (at <= 0 || at >= mineT) continue;
                    var h = lo + ld * at; var r = t.Rect; const float m = 0.08f;
                    if (h.x < r.xMin - m || h.x > r.xMax + m || h.z < r.yMin - m || h.z > r.yMax + m) continue;
                    if (t.y < highest - 0.02f && body < at - 0.12f) continue;          // that shelf is behind the front of the piece
                    mine = t; mineT = at; mineH = new Vector2(h.x, h.z);
                }
                if (mine == null && !float.IsInfinity(body))
                {   // its front, its side, or the vase that is part of it: the top nearest to there
                    var h = lo + ld * body; float bd = float.MaxValue;
                    foreach (var t in tops) { float dd = Mathf.Abs(t.y - h.y) + (t.y < h.y - 0.05f ? 0.3f : 0); if (dd < bd) { bd = dd; mine = t; } }
                    mineT = body; mineH = new Vector2(h.x, h.z);
                }
                if (mine == null || mineT >= bestT) continue;
                best = f; on = mine; bestT = mineT; bestH = mineH;
            }
            if (!best) return false;
            float rel = yaw - best.lyaw;
            if (grab != default) bestH += Rot(grab.x, grab.y, -best.lyaw);
            var R = on.Rect; float g = fine ? 0.01f : 0.05f;
            var mid = R.center;
            // the middle of the footprint: on the top's own middle when close to it, else a 5 cm grid from there
            var p = new Vector2(mid.x + Mathf.Round((bestH.x - mid.x) / g) * g, mid.y + Mathf.Round((bestH.y - mid.y) / g) * g);
            if (!fine)
            {
                if (Mathf.Abs(bestH.x - mid.x) < 0.06f) { p.x = mid.x; Snapped = "Middle of the " + Lower(best.Item.name); }
                if (Mathf.Abs(bestH.y - mid.y) < 0.06f) p.y = mid.y;
            }
            pose.host = best;
            pose.pos = OnTopPoint(best, on, b, rel, p);
            return true;
        }
        /// <summary>The frame position of a piece whose footprint's middle is at p on a host's top, kept on the board.</summary>
        static Vector3 OnTopPoint(SidFurniture host, SidDecorTop top, Bounds b, float rel, Vector2 p)
        {
            var R = top.Rect; var c = Rot(b.center.x, b.center.z, rel); const float over = 0.02f;
            Corners(b, new Vector3(-c.x, 0, -c.y), rel, 0, poly);
            float ex = 0, ez = 0; for (int k = 0; k < 4; k++) { ex = Mathf.Max(ex, Mathf.Abs(poly[k].x)); ez = Mathf.Max(ez, Mathf.Abs(poly[k].y)); }
            p.x = 2 * ex > R.width + 2 * over ? R.center.x : Mathf.Clamp(p.x, R.xMin - over + ex, R.xMax + over - ex);
            p.y = 2 * ez > R.height + 2 * over ? R.center.y : Mathf.Clamp(p.y, R.yMin - over + ez, R.yMax + over - ez);
            var w = Rot(p.x - c.x, p.y - c.y, host.lyaw);
            return new Vector3(host.lpos.x + w.x, host.lpos.y + top.y, host.lpos.z + w.y);
        }

        /// <summary>Does the piece stand on the host's top there: enough board under its foot, and room for all of it beside and
        /// under what is already part of the host?  Null = yes.</summary>
        static string OnTop(SidItem it, Bounds b, SidPose pose)
        {
            var host = pose.host; var hi = host ? host.Item : null; var top = hi != null ? TopAt(hi, pose.pos.y - host.lpos.y) : null;
            if (top == null) return "Put it on a table, a shelf or a counter";
            return Stands(b, SidDecorShapes.Get(it.id), top, Rot(pose.pos.x - host.lpos.x, pose.pos.z - host.lpos.z, -host.lyaw), pose.yaw - host.lyaw, hi.name);
        }
        /// <summary>The same for a piece of this shape at a spot (host's own x / z) on a top; the editor's measuring asks it too,
        /// to leave out boards nothing in the game fits on.</summary>
        public static string Stands(Bounds b, SidDecorShape shape, SidDecorTop top, Vector2 lp, float rel, string hostName)
        {
            int under = 0, foot = 0; bool tall = false, taken = false; Vector2 sum = Vector2.zero;
            void Cell(float x, float z, float height, bool stands)
            {
                x = Mathf.Clamp(x, b.min.x + 0.01f, Mathf.Max(b.min.x + 0.01f, b.max.x - 0.01f)); z = Mathf.Clamp(z, b.min.z + 0.01f, Mathf.Max(b.min.z + 0.01f, b.max.z - 0.01f));
                var l = lp + Rot(x, z, rel); var c = top.At(l.x, l.y); float room = SidDecorTop.Room(c);
                if (room < height - 0.015f) { if (room > 0.1f) tall = true; else taken = true; }
                if (!stands) return;
                foot++; sum += l; if (SidDecorTop.Board(c)) under++;
            }
            if (shape != null)
            {
                int low = 64;
                foreach (var m in shape.cells) if (m != 0) low = Mathf.Min(low, Low(m));
                for (int k = 0; k < shape.nz; k++)
                    for (int i = 0; i < shape.nx; i++)
                    {
                        ulong m = shape.cells[k * shape.nx + i]; if (m == 0) continue;
                        Cell(shape.x0 + (i + 0.5f) * SidDecorShape.Cell, shape.z0 + (k + 0.5f) * SidDecorShape.Cell, Mathf.Min((High(m) + 1) * SidDecorShape.Cell, b.max.y), Low(m) == low);
                    }
            }
            else
                for (float z = b.min.z + 0.0125f; z < b.max.z; z += 0.025f)
                    for (float x = b.min.x + 0.0125f; x < b.max.x; x += 0.025f) Cell(x, z, b.max.y, true);
            if (taken) return "Not enough room there on the " + Lower(hostName);
            if (tall) return "Too tall to fit there";
            var mid = foot > 0 ? sum / foot : lp;
            if (foot > 0 && under < foot * 0.6f || !SidDecorTop.Board(top.At(mid.x, mid.y)) && under < foot * 0.9f) return "Not enough room there on the " + Lower(hostName);
            return null;
        }
        static int Low(ulong m) { int n = 0; while ((m & 1) == 0) { m >>= 1; n++; } return n; }
        static int High(ulong m) { int n = -1; while (m != 0) { m >>= 1; n++; } return n; }

        // ------------------------------------------------------------ the nearest spot that works
        /// <summary>The pose itself when it works, or the nearest one close by that does (30 cm on a top, 40 cm on the floor, 60 cm
        /// along a wall): pointing near enough is enough.  With nothing that works close by, the pose as aimed.</summary>
        public static SidPose Settle(SidHomeContext ctx, SidItem it, Bounds b, SidPose pose, SidFurniture self, List<SidFurniture> carried)
        {
            if (pose.mount == "surface" && !pose.host) return pose;
            if (Check(ctx, it, b, pose, self, carried, false) == null) return pose;
            var p = pose;
            if (pose.mount == "wall")
            {
                if (pose.wall < 0) return pose;
                var u = Dir(ctx.layout.walls[pose.wall]);
                for (int k = 1; k <= 12; k++)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        // along the wall first; then up or down past what is in the way
                        p.pos = pose.pos + new Vector3(u.x, 0, u.y) * (side * k * 0.05f);
                        if (Check(ctx, it, b, p, self, carried, false) == null) return p;
                        if (k > 8) continue;
                        p.pos = pose.pos + Vector3.up * (-side * k * 0.05f);
                        if (Check(ctx, it, b, p, self, carried, false) == null) return p;
                    }
                return pose;
            }
            bool on = pose.mount == "surface"; float step = on ? 0.05f : 0.1f; int rings = on ? 6 : 4;
            for (int ring = 1; ring <= rings; ring++)
            {
                int n = ring == 1 ? 8 : 16;
                for (int k = 0; k < n; k++)
                {
                    float a = k * Mathf.PI * 2 / n; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (ring * step);
                    p.pos = pose.pos + new Vector3(d.x, 0, d.y);
                    if (Check(ctx, it, b, p, self, carried, false) == null) return p;
                }
            }
            return pose;
        }

        // ------------------------------------------------------------ validity
        /// <summary>Why the piece cannot go there, or null when it can.  self / carried are ignored as obstacles
        /// (the piece in hand and what rides on it); reach = also check nothing gets cut off from the door.</summary>
        public static string Check(SidHomeContext ctx, SidItem it, Bounds b, SidPose pose, SidFurniture self, List<SidFurniture> carried, bool reach = true)
        {
            var L = ctx != null ? ctx.layout : null;
            if (!L || it == null) return "You can only decorate inside your home";
            if (ctx.garden && !SidGardenRules.Outdoor(it)) return "That belongs indoors";
            if (!ctx.garden && SidGardenRules.GardenOnly(it)) return "That goes in the garden";
            // a house shown room by room: you arrange the room you are in (the others aren't drawn)
            if (!SidRoomView.Allows(ctx, pose.pos)) return "Go into that room to decorate it";
            float ceil = L.ceiling;
            if (it.hangs && ctx.garden) return "It needs a ceiling to hang from";
            if (it.hangs) b.center += Vector3.up * SidDeptCeilingMount.LiftIn(ctx);          // it hangs from this room's own ceiling
            else if (pose.pos.y + b.max.y > ceil - 0.02f) return "Too tall to fit under the ceiling";
            switch (pose.mount)
            {
                case "wall":
                {
                    if (pose.wall < 0 || pose.wall >= L.walls.Count) return "Hang it on a wall";
                    var w = L.walls[pose.wall];
                    WallSpan(b, pose.pos, pose.yaw, w, out float lo, out float hi);
                    float y0 = pose.pos.y + b.min.y, y1 = pose.pos.y + b.max.y;
                    if (lo < 0.01f || hi > w.Length - 0.01f) return "Not enough wall here";
                    if (y0 < 0.05f) return "Hang it a little higher";
                    if (w.openings != null)
                        foreach (var op in w.openings)
                            if (hi > op.from + 0.01f && lo < op.to - 0.01f && y1 > op.bottom + 0.01f && y0 < op.top - 0.01f)
                                return op.door ? "Not over the doorway" : "Not over the window";
                    // pictures that came with the house (they can't be moved)
                    var fixedDecor = SidHome.FixedDecor(ctx);
                    if (fixedDecor != null)
                        foreach (var fd in fixedDecor)
                            if (fd.wall == pose.wall && hi > fd.from && lo < fd.to && y1 > fd.bottom && y0 < fd.top) return "A picture already hangs there";
                    foreach (var fd in ctx.extraFixed)
                        if (fd.wall == pose.wall && hi > fd.from && lo < fd.to && y1 > fd.bottom && y0 < fd.top) return "The chore board hangs there";
                    break;
                }
                case "surface":
                {
                    var no = OnTop(it, b, pose); if (no != null) return no;
                    break;
                }
                default:     // floor / rug
                {
                    Corners(b, pose.pos, pose.yaw, Shrink, poly);
                    for (int k = 0; k < 4; k++) if (!L.InsideRooms(poly[k])) return ctx.garden ? "Keep it inside the hedges" : "It doesn't fit inside the room";
                    for (int i = 0; i < L.walls.Count; i++) if (Crosses(L.walls[i].a, L.walls[i].b, poly)) return "It would poke through the wall";
                    if (pose.mount != "rug" && !it.hangs)          // (a lamp on the ceiling is in nobody's way)
                    {
                        for (int i = 0; i < L.keepClear.Count; i++) { RectPoly(L.keepClear[i], other); if (Overlap(poly, other)) return ctx.garden ? "Keep the beds, the path and the patio clear" : DoorNear(L, L.keepClear[i]) ? "Keep the doorway clear" : "Leave a way through the room"; }
                        for (int i = 0; i < L.walls.Count; i++)
                        {
                            var w = L.walls[i]; if (w.openings == null) continue;
                            var dir = Dir(w);
                            foreach (var op in w.openings)
                            {
                                if (!op.door) continue;
                                var p0 = w.a + dir * (op.from - 0.05f); var p1 = w.a + dir * (op.to + 0.05f);
                                other[0] = p0; other[1] = p1; other[2] = p1 + w.inward * 1.0f; other[3] = p0 + w.inward * 1.0f;
                                if (Overlap(poly, other)) return "Keep the doorway clear";
                            }
                        }
                    }
                    break;
                }
            }
            // tall pieces under what hangs from the ceiling (pendant shades, beams): the poly is the footprint just tested
            if ((pose.mount == "floor" || pose.mount == "surface" || pose.mount == "rug") && L.overhead != null)
            {
                if (pose.mount == "surface") Corners(b, pose.pos, pose.yaw, Shrink, poly);
                float top = pose.pos.y + b.max.y - (it.hangs ? 0.25f : 0);        // (a hanging lamp may start beside a beam, not hang through another lamp)
                foreach (var o in L.overhead)
                    if (top > o.min.y) { RectPoly(Rect.MinMaxRect(o.min.x, o.min.z, o.max.x, o.max.z), other); if (Overlap(poly, other)) return "It would bump into the lamp or beam overhead"; }
            }
            var blocker = Blocker(ctx, it, b, pose, self, carried);
            if (blocker != null) return blocker;
            if (carried != null && carried.Count > 0) { var with = Carried(ctx, pose, self, carried); if (with != null) return with; }
            if (reach && pose.mount == "floor" && !it.hangs)
            {
                var cut = SidDecorReach.Cuts(ctx, it, b, pose, self, carried);
                if (cut != null) return "That would block the way to " + cut;
            }
            return null;
        }
        static bool DoorNear(SidInteriorLayout L, Rect r)
        {
            var g = new Rect(r.xMin - 0.15f, r.yMin - 0.15f, r.width + 0.3f, r.height + 0.3f);
            foreach (var w in L.walls)
            {
                if (w.openings == null) continue; var dir = Dir(w);
                foreach (var op in w.openings) if (op.door && g.Contains(w.a + dir * ((op.from + op.to) / 2))) return true;
            }
            return false;
        }
        public static string Lower(string name) => string.IsNullOrEmpty(name) ? "piece" : char.ToLowerInvariant(name[0]) + name.Substring(1);

        /// <summary>What stands on the piece has to fit where it goes too: under the ceiling and the wall cabinets.</summary>
        static string Carried(SidHomeContext ctx, SidPose pose, SidFurniture self, List<SidFurniture> carried)
        {
            if (!self) return null;
            float turn = pose.yaw - self.lyaw; var q = Quaternion.Euler(0, turn, 0);
            foreach (var c in carried)
            {
                if (!c || c.Item == null || c == self) continue;
                var p = new SidPose { pos = pose.pos + q * (c.lpos - self.lpos), yaw = c.lyaw + turn, mount = "surface", wall = -1, host = self };
                if (p.pos.y + c.bounds.max.y > ctx.layout.ceiling - 0.02f) return "The " + Lower(c.Item.name) + " on it would touch the ceiling";
                var no = Blocker(ctx, c.Item, c.bounds, p, self, carried);
                if (no != null) return "The " + Lower(c.Item.name) + " on it " + (no.StartsWith("It ") ? Lower(no.Substring(3)) : "doesn't fit there");
            }
            return null;
        }

        /// <summary>Physics pass (walls, fixed fittings, other furniture), with the oriented model box; another piece only counts
        /// when the real shapes meet (SidDecorShapes), not when an empty corner of its box is in the way.</summary>
        static string Blocker(SidHomeContext ctx, SidItem it, Bounds b, SidPose pose, SidFurniture self, List<SidFurniture> carried)
        {
            var lo = b.min; var hi = b.max;
            lo.x += 0.015f; lo.z += 0.015f; hi.x -= 0.015f; hi.z -= 0.015f; hi.y -= 0.01f;
            lo.y = Mathf.Max(lo.y, 0) + (pose.mount == "surface" ? 0.015f : 0.035f);
            if (pose.mount == "rug") { lo.y = 0.02f; hi.y = 0.05f; }
            if (hi.y <= lo.y) hi.y = lo.y + 0.01f;
            if (pose.mount == "wall") { lo.z += 0.012f; }
            var c = (lo + hi) / 2; var e = Vector3.Max((hi - lo) / 2, new Vector3(0.005f, 0.005f, 0.005f));
            var rot = Quaternion.Euler(0, ctx.YawToWorld(pose.yaw), 0);
            var world = ctx.ToWorld(pose.pos + Quaternion.Euler(0, pose.yaw, 0) * c);
            int n = Physics.OverlapBoxNonAlloc(world, e, hits, rot, Mask, QueryTriggerInteraction.Collide);
            var player = SidPlayer.I ? SidPlayer.I.transform : null;
            for (int i = 0; i < n; i++)
            {
                var col = hits[i]; if (!col) continue;
                if (player && col.transform.IsChildOf(player)) continue;
                var f = col.GetComponentInParent<SidFurniture>();
                if (f)
                {
                    if (f == self || f.home != ctx || (carried != null && carried.Contains(f))) continue;
                    if (pose.mount == "rug") { if (f.mount == "rug") return "It would overlap the " + Lower(f.Item?.name); continue; }
                    if (f.mount == "rug") continue;
                    if (pose.mount == "surface" && f == pose.host) continue;
                    float mine = it.hangs ? SidDeptCeilingMount.LiftIn(ctx) : 0, theirs = f.Item != null && f.Item.hangs ? SidDeptCeilingMount.LiftIn(ctx) : 0;
                    if (!SidDecorShapes.Collide(SidDecorShapes.Get(it.id), b, pose.pos + Vector3.up * mine, pose.yaw, SidDecorShapes.Get(f.item), f.bounds, f.lpos + Vector3.up * theirs, f.lyaw)) continue;
                    return "It bumps into the " + Lower(f.Item?.name);
                }
                if (col.isTrigger || col is CharacterController) continue;
                if (pose.mount == "rug") continue;           // rugs lie under everything else
                return pose.mount == "wall" ? "Something's in the way on that wall" : ctx.garden ? "Something's in the way there" : "It would poke through the wall";
            }
            return null;
        }

        /// <summary>Is a world point behind a wall the player can see (one the cut-away keeps)?  Used so the
        /// cursor never grabs furniture through a wall that is still standing.</summary>
        public static bool BehindVisibleWall(SidHomeContext ctx, Vector3 camWorld, Vector3 pointWorld, Vector3 focusWorld)
        {
            var L = ctx.layout; if (!L) return false;
            var c = ctx.ToLocal(camWorld); var p = ctx.ToLocal(pointWorld); var f = ctx.ToLocal(focusWorld);
            var c2 = XZ(c); var p2 = XZ(p); var f2 = XZ(f);
            for (int i = 0; i < L.walls.Count; i++)
            {
                var w = L.walls[i]; var n = w.inward;
                float sc = Vector2.Dot(c2 - w.a, n), sf = Vector2.Dot(f2 - w.a, n), sp = Vector2.Dot(p2 - w.a, n);
                if (sc * sf < 0) continue;                       // camera and focus on opposite sides: this wall is cut away
                if (sc * sp >= 0) continue;                      // the point is on the camera's side
                // where the sight line crosses the face: inside the wall's span and below its top?
                float t = sc / (sc - sp); var x = Vector3.Lerp(c, p, t);
                var dir = Dir(w); float s = Vector2.Dot(XZ(x) - w.a, dir);
                if (s < 0 || s > w.Length || x.y > (w.height > 0 ? w.height : L.ceiling)) continue;
                bool open = false;
                if (w.openings != null) foreach (var op in w.openings) if (s > op.from && s < op.to && x.y > op.bottom && x.y < op.top) open = true;
                if (!open) return true;
            }
            return false;
        }
    }

    /// <summary>Walkability of a home on a 20 cm grid: from the front door, can you still get into every room
    /// and up to the bed, the sewing table, the sink, the stove...?  Answers "what would this pose cut off".</summary>
    public static class SidDecorReach
    {
        const float Cell = 0.2f;
        static float Clear;
        static bool[] blocked = new bool[0]; static bool[] seen = new bool[0]; static int[] queue = new int[0];
        static int nx, nz; static Vector2 origin;
        struct Target { public Vector2 p; public float r; public string name; public Rect room; public bool isRoom; }
        static readonly List<Target> targets = new List<Target>();
        static readonly List<bool> baseline = new List<bool>();
        static readonly Vector2[] q = new Vector2[4];
        static SidHomeContext baseCtx; static SidFurniture baseSelf; static int baseCount;

        /// <summary>The first room or appliance the pose would cut off from the front door (null = none).</summary>
        public static string Cuts(SidHomeContext ctx, SidItem it, Bounds b, SidPose pose, SidFurniture self, List<SidFurniture> carried)
        {
            if (ctx.layout.rooms.Count == 0) return null;
            // what is reachable without the piece in hand (kept while the same piece is held)
            if (baseCtx != ctx || baseSelf != self || baseCount != SidHome.PieceCount)
            {
                Run(ctx, self, carried, false, b, pose);
                Targets(ctx, self, null, pose);
                baseline.Clear();
                for (int i = 0; i < targets.Count; i++) baseline.Add(Reached(targets[i]));
                baseCtx = ctx; baseSelf = self; baseCount = SidHome.PieceCount;
            }
            Run(ctx, self, carried, true, b, pose);
            Targets(ctx, self, self, pose);
            for (int i = 0; i < targets.Count; i++)
            {
                if (Reached(targets[i])) continue;
                if (i < baseline.Count && !baseline[i]) continue;      // already out of reach before: not this piece's doing
                return targets[i].name;
            }
            return null;
        }

        /// <summary>Forget the cached "before" picture (a piece was placed, moved or put away).</summary>
        public static void Invalidate() { baseCtx = null; }

        /// <summary>Can you walk to a world point from the front door, past the furniture as it stands now?
        /// (The answer holds until the next reach query.)</summary>
        public static System.Func<Vector3, bool> FromDoor(SidHomeContext ctx)
        {
            if (ctx.layout.rooms.Count == 0) return _ => true;
            Run(ctx, null, null, false, default, default);
            return w => Reached(new Target { p = SidDecorPlacement.XZ(ctx.ToLocal(w)), r = 0.3f });
        }

        static void Targets(SidHomeContext ctx, SidFurniture self, SidFurniture held, SidPose pose)
        {
            targets.Clear();
            var L = ctx.layout;
            for (int i = 0; i < L.rooms.Count; i++)
            {
                var r = L.rooms[i];
                string name = i < L.roomNames.Count && !string.IsNullOrEmpty(L.roomNames[i]) ? "the " + SidDecorPlacement.Lower(L.roomNames[i]) : "a room";
                targets.Add(new Target { p = r.center, r = Mathf.Max(r.width, r.height), name = name, room = r, isRoom = true });
            }
            if (SidPlayer.I && ctx.Contains(SidPlayer.I.transform.position))
                targets.Add(new Target { p = SidDecorPlacement.XZ(ctx.ToLocal(SidPlayer.I.transform.position)), r = Cell, name = "where you're standing" });
            foreach (var f in SidHome.Pieces) if (f && f.home == ctx && f != self) Uses(f, f.lpos, f.lyaw);
            if (held) Uses(held, pose.pos, pose.yaw);
        }
        /// <summary>The spots a piece is used from (bed, sewing table, sink...), in the frame.</summary>
        static void Uses(SidFurniture f, Vector3 pos, float yaw)
        {
            if (f.useSpots == null) return;
            for (int i = 0; i < f.useSpots.Length; i++)
            {
                var l = f.useSpots[i];
                targets.Add(new Target { p = new Vector2(pos.x, pos.z) + SidDecorPlacement.Rot(l.x, l.z, yaw), r = f.Item != null && f.Item.essential == "bed" ? 1.0f : 0.8f, name = f.useNames[i] });
            }
        }

        static bool Reached(Target target)
        {
            var p = target.p; float r = target.r;
            int cx0 = Mathf.Max(0, Mathf.FloorToInt((p.x - r - origin.x) / Cell)), cx1 = Mathf.Min(nx - 1, Mathf.CeilToInt((p.x + r - origin.x) / Cell));
            int cz0 = Mathf.Max(0, Mathf.FloorToInt((p.y - r - origin.y) / Cell)), cz1 = Mathf.Min(nz - 1, Mathf.CeilToInt((p.y + r - origin.y) / Cell));
            float r2 = r * r;
            for (int z = cz0; z <= cz1; z++)
                for (int x = cx0; x <= cx1; x++)
                {
                    int i = z * nx + x; if (!seen[i]) continue;
                    var c = origin + new Vector2((x + 0.5f) * Cell, (z + 0.5f) * Cell);
                    if (target.isRoom ? target.room.Contains(c) : (c - p).sqrMagnitude <= r2) return true;
                }
            return false;
        }

        static void Run(SidHomeContext ctx, SidFurniture self, List<SidFurniture> carried, bool withPose, Bounds b, SidPose pose)
        {
            var L = ctx.layout;
            // Resolve the capsule once per grid rebuild, rather than per wall/cell query.
            var scale = ctx.frame.lossyScale;
            Clear = SidPlayerNavigation.ClearanceRadius / Mathf.Max(0.001f, Mathf.Min(Mathf.Abs(scale.x), Mathf.Abs(scale.z)));
            // grid over the rooms
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var r in L.rooms) { x0 = Mathf.Min(x0, r.xMin); z0 = Mathf.Min(z0, r.yMin); x1 = Mathf.Max(x1, r.xMax); z1 = Mathf.Max(z1, r.yMax); }
            if (x1 <= x0) { nx = nz = 0; return; }
            origin = new Vector2(x0 - Cell, z0 - Cell);
            nx = Mathf.CeilToInt((x1 - x0) / Cell) + 2; nz = Mathf.CeilToInt((z1 - z0) / Cell) + 2;
            int count = nx * nz;
            if (blocked.Length < count) { blocked = new bool[count]; seen = new bool[count]; queue = new int[count]; }
            for (int z = 0; z < nz; z++)
                for (int x = 0; x < nx; x++)
                {
                    var c = origin + new Vector2((x + 0.5f) * Cell, (z + 0.5f) * Cell);
                    bool free = L.InsideRooms(c) || InDoorway(L, c);
                    if (free)
                        for (int w = 0; w < L.walls.Count && free; w++) free = !NearWall(L.walls[w], c);
                    blocked[z * nx + x] = !free; seen[z * nx + x] = false;
                }
            foreach (var f in SidHome.Pieces)
            {
                if (!f || f.home != ctx || f == self || f.mount != "floor" || f.Item != null && f.Item.hangs || (carried != null && carried.Contains(f))) continue;
                Stamp(f.bounds, f.lpos, f.lyaw);
            }
            if (withPose) Stamp(b, pose.pos, pose.yaw);
            // flood from just inside the front door
            var start = SidDecorPlacement.XZ(ctx.ToLocal(ctx.entrance.pos));
            int s = Nearest(start);
            if (s < 0) return;
            int head = 0, tail = 0; queue[tail++] = s; seen[s] = true;
            while (head < tail)
            {
                int i = queue[head++]; int x = i % nx, z = i / nx;
                if (x > 0) Push(i - 1, ref tail); if (x < nx - 1) Push(i + 1, ref tail);
                if (z > 0) Push(i - nx, ref tail); if (z < nz - 1) Push(i + nx, ref tail);
            }
        }
        static void Push(int i, ref int tail) { if (blocked[i] || seen[i]) return; seen[i] = true; queue[tail++] = i; }
        static int Nearest(Vector2 p)
        {
            int best = -1; float bd = 1.2f * 1.2f;
            for (int i = 0; i < nx * nz; i++)
            {
                if (blocked[i]) continue;
                var c = origin + new Vector2((i % nx + 0.5f) * Cell, (i / nx + 0.5f) * Cell);
                float d = (c - p).sqrMagnitude; if (d < bd) { bd = d; best = i; }
            }
            return best;
        }
        static void Stamp(Bounds b, Vector3 pos, float yaw)
        {
            SidDecorPlacement.Corners(b, pos, yaw, -Clear, q);
            float x0 = Mathf.Min(Mathf.Min(q[0].x, q[1].x), Mathf.Min(q[2].x, q[3].x)), x1 = Mathf.Max(Mathf.Max(q[0].x, q[1].x), Mathf.Max(q[2].x, q[3].x));
            float z0 = Mathf.Min(Mathf.Min(q[0].y, q[1].y), Mathf.Min(q[2].y, q[3].y)), z1 = Mathf.Max(Mathf.Max(q[0].y, q[1].y), Mathf.Max(q[2].y, q[3].y));
            int cx0 = Mathf.Max(0, Mathf.FloorToInt((x0 - origin.x) / Cell)), cx1 = Mathf.Min(nx - 1, Mathf.FloorToInt((x1 - origin.x) / Cell));
            int cz0 = Mathf.Max(0, Mathf.FloorToInt((z0 - origin.y) / Cell)), cz1 = Mathf.Min(nz - 1, Mathf.FloorToInt((z1 - origin.y) / Cell));
            for (int z = cz0; z <= cz1; z++)
                for (int x = cx0; x <= cx1; x++)
                {
                    var c = origin + new Vector2((x + 0.5f) * Cell, (z + 0.5f) * Cell);
                    if (Inside(c, q)) blocked[z * nx + x] = true;
                }
        }
        static bool Inside(Vector2 p, Vector2[] poly)
        {
            bool pos = false, neg = false;
            for (int i = 0; i < 4; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % 4];
                float c = (b.x - a.x) * (p.y - a.y) - (b.y - a.y) * (p.x - a.x);
                if (c > 0) pos = true; else if (c < 0) neg = true;
                if (pos && neg) return false;
            }
            return true;
        }
        static bool NearWall(SidWallSeg w, Vector2 c)
        {
            var d = w.b - w.a; float len = d.magnitude; if (len < 1e-4f) return false;
            var u = d / len; float s = Vector2.Dot(c - w.a, u);
            if (s < -Clear || s > len + Clear) return false;
            float dist = Mathf.Abs(Vector2.Dot(c - w.a, w.inward));
            if (dist > Clear) return false;
            if (w.openings != null) foreach (var op in w.openings) if (op.door && s > op.from + Clear && s < op.to - Clear) return false;
            return true;
        }
        static bool InDoorway(SidInteriorLayout L, Vector2 c)
        {
            foreach (var w in L.walls)
            {
                if (w.openings == null) continue;
                var d = w.b - w.a; float len = d.magnitude; if (len < 1e-4f) continue; var u = d / len;
                float s = Vector2.Dot(c - w.a, u), across = Vector2.Dot(c - w.a, w.inward);
                foreach (var op in w.openings) if (op.door && s > op.from && s < op.to && across > -0.35f && across < 0.05f) return true;
            }
            return false;
        }
    }
}
