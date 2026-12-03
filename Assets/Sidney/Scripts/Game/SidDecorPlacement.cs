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
    /// SidHomeContext so the cottage and plot houses behave the same: grid + wall-edge snapping, wall and
    /// table-top targets, and validity (inside a room, through no wall, out of doorways and walkways, not
    /// into other furniture, under the ceiling, never cutting a room or a bed / stove / sink off from the
    /// front door).  Allocation-free in play: fixed buffers, no LINQ.</summary>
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
        static Vector2 Dir(SidWallSeg w) { var d = w.b - w.a; float l = d.magnitude; return l > 1e-5f ? d / l : Vector2.right; }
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

        /// <summary>Floor pose with its footprint centred on the cursor, on the frame grid, edges pulled flush to nearby walls.</summary>
        public static SidPose FloorPose(SidHomeContext ctx, Vector3 point, Bounds b, float yaw, bool fine, bool rug)
        {
            var c = Rot(b.center.x, b.center.z, yaw);
            var p = new Vector3(point.x - c.x, 0, point.z - c.y);
            float g = fine ? 0.05f : 0.25f;
            p.x = Mathf.Round(p.x / g) * g; p.z = Mathf.Round(p.z / g) * g;
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, Mathf.Round(yaw / 90) * 90)) < 0.5f) EdgeSnap(ctx, b, ref p, yaw, fine ? 0.07f : 0.3f);
            return new SidPose { pos = p, yaw = yaw, mount = rug ? "rug" : "floor", wall = -1 };
        }

        /// <summary>Slide an axis-aligned footprint so the side nearest a wall sits flush against it.</summary>
        static void EdgeSnap(SidHomeContext ctx, Bounds b, ref Vector3 p, float yaw, float reach)
        {
            Corners(b, p, yaw, 0, poly);
            float x0 = Mathf.Min(poly[0].x, poly[2].x), x1 = Mathf.Max(poly[0].x, poly[2].x), z0 = Mathf.Min(poly[0].y, poly[2].y), z1 = Mathf.Max(poly[0].y, poly[2].y);
            float bestX = reach, bestZ = reach, dx = 0, dz = 0;
            var walls = ctx.layout.walls;
            for (int i = 0; i < walls.Count; i++)
            {
                var w = walls[i]; var n = w.inward;
                if (Mathf.Abs(n.x) > 0.99f)
                {
                    float face = w.a.x, lo = Mathf.Min(w.a.y, w.b.y), hi = Mathf.Max(w.a.y, w.b.y);
                    if (z1 <= lo + 0.05f || z0 >= hi - 0.05f) continue;           // not alongside this wall
                    float want = n.x > 0 ? face + Gap - x0 : face - Gap - x1;      // move so the near edge is flush
                    if (Mathf.Abs(want) < bestX && (n.x > 0 ? x0 > face - 0.2f : x1 < face + 0.2f)) { bestX = Mathf.Abs(want); dx = want; }
                }
                else if (Mathf.Abs(n.y) > 0.99f)
                {
                    float face = w.a.y, lo = Mathf.Min(w.a.x, w.b.x), hi = Mathf.Max(w.a.x, w.b.x);
                    if (x1 <= lo + 0.05f || x0 >= hi - 0.05f) continue;
                    float want = n.y > 0 ? face + Gap - z0 : face - Gap - z1;
                    if (Mathf.Abs(want) < bestZ && (n.y > 0 ? z0 > face - 0.2f : z1 < face + 0.2f)) { bestZ = Mathf.Abs(want); dz = want; }
                }
            }
            p.x += dx; p.z += dz;
        }

        /// <summary>Wall pose: on the wall face under the cursor (the nearest face the camera looks at), centred
        /// on the grid along the wall, its back flush on the face, at its hanging height.</summary>
        public static bool WallPose(SidHomeContext ctx, Ray worldRay, Bounds b, float wallY, bool fine, out SidPose pose)
        {
            pose = new SidPose { mount = "wall", wall = -1 };
            var L = ctx.layout; if (!L) return false;
            var o = ctx.frame.InverseTransformPoint(worldRay.origin); var d = ctx.frame.InverseTransformDirection(worldRay.direction);
            var o2 = new Vector2(o.x, o.z); var d2 = new Vector2(d.x, d.z);
            int best = -1; float bestT = float.MaxValue, bestS = 0, bestY = 0;
            for (int i = 0; i < L.walls.Count; i++)
            {
                var w = L.walls[i]; var n = w.inward;
                if (Vector2.Dot(o2 - w.a, n) <= 0.02f) continue;        // we are behind this face (it is cut away)
                float dn = Vector2.Dot(d2, n); if (dn > -1e-4f) continue;
                float t = Vector2.Dot(w.a - o2, n) / dn; if (t <= 0 || t >= bestT) continue;
                var h = o + d * t; var u = Dir(w); float s = Vector2.Dot(new Vector2(h.x, h.z) - w.a, u);
                if (s < -0.1f || s > w.Length + 0.1f || h.y < -0.1f || h.y > (w.height > 0 ? w.height : L.ceiling) + 0.3f) continue;
                best = i; bestT = t; bestS = s; bestY = h.y;
            }
            if (best < 0)
            {
                // nothing under the cursor: the wall nearest to where it points on the floor
                if (!FloorPoint(ctx, worldRay, 0, out var fp)) return false;
                float bestD = 2.5f;
                for (int i = 0; i < L.walls.Count; i++)
                {
                    var w = L.walls[i]; var u = Dir(w);
                    if (Vector2.Dot(o2 - w.a, w.inward) <= 0.02f) continue;
                    float s = Mathf.Clamp(Vector2.Dot(XZ(fp) - w.a, u), 0, w.Length);
                    float dd = Vector2.Distance(XZ(fp), w.a + u * s);
                    if (dd < bestD) { bestD = dd; best = i; bestS = s; bestY = 1.5f; }
                }
                if (best < 0) return false;
            }
            var wall = L.walls[best]; var dir = Dir(wall);
            float yaw = YawOf(wall.inward);
            float sign = Vector2.Dot(Rot(1, 0, yaw), dir) >= 0 ? 1 : -1;
            float g = fine ? 0.05f : 0.25f;
            float centre = Mathf.Round(bestS / g) * g;
            // keep the whole piece on this stretch of wall
            float lo = sign > 0 ? b.min.x : -b.max.x, hi = sign > 0 ? b.max.x : -b.min.x;
            centre = Mathf.Clamp(centre, 0.02f - lo, wall.Length - 0.02f - hi);
            float y = wallY;
            if (fine)
            {
                float ceil = wall.height > 0 ? wall.height : L.ceiling;
                y = Mathf.Round((bestY - b.center.y) / 0.05f) * 0.05f;
                y = Mathf.Clamp(y, 0.35f - b.min.y, ceil - 0.04f - b.max.y);
            }
            var at = wall.a + dir * centre + wall.inward * (Gap * 0.5f - b.min.z);
            pose.pos = new Vector3(at.x, y, at.y); pose.yaw = yaw; pose.wall = best;
            return true;
        }

        /// <summary>Table-top pose: the nearest usable top under the cursor among this home's pieces.</summary>
        public static bool SurfacePose(SidHomeContext ctx, Ray worldRay, Bounds b, float yaw, bool fine, SidFurniture self, List<SidFurniture> carried, out SidPose pose)
        {
            pose = new SidPose { mount = "surface", wall = -1, yaw = yaw };
            var o = ctx.frame.InverseTransformPoint(worldRay.origin); var d = ctx.frame.InverseTransformDirection(worldRay.direction);
            if (d.y > -1e-4f) return false;
            SidFurniture best = null; float bestT = float.MaxValue; Vector2 bestH = Vector2.zero;
            foreach (var f in SidHome.Pieces)
            {
                if (!f || f.home != ctx || f == self || (carried != null && carried.Contains(f))) continue;
                var it = f.Item; if (it == null || !it.IsHost) continue;
                float top = f.lpos.y + it.surfaceTop;
                float t = (top - o.y) / d.y; if (t <= 0 || t >= bestT) continue;
                var h = o + d * t;
                var hl = Rot(h.x - f.lpos.x, h.z - f.lpos.z, -f.lyaw);
                var r = it.surfaceRect;
                if (hl.x < r.xMin - 0.12f || hl.x > r.xMax + 0.12f || hl.y < r.yMin - 0.12f || hl.y > r.yMax + 0.12f) continue;
                best = f; bestT = t; bestH = hl;
            }
            if (!best) return false;
            var hi = best.Item;
            float rel = yaw - best.lyaw;
            var c = Rot(b.center.x, b.center.z, rel);
            var p = bestH - c;
            float g = fine ? 0.02f : 0.05f;
            p.x = Mathf.Round(p.x / g) * g; p.y = Mathf.Round(p.y / g) * g;
            // keep it on the top: clamp the rotated footprint inside the usable rect (a little overhang is fine)
            Corners(b, new Vector3(p.x, 0, p.y), rel, 0, poly);
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            for (int k = 0; k < 4; k++) { x0 = Mathf.Min(x0, poly[k].x); x1 = Mathf.Max(x1, poly[k].x); z0 = Mathf.Min(z0, poly[k].y); z1 = Mathf.Max(z1, poly[k].y); }
            var R = hi.surfaceRect; const float over = 0.06f;
            if (x1 - x0 <= R.width + 2 * over) p.x += Mathf.Max(0, R.xMin - over - x0) - Mathf.Max(0, x1 - R.xMax - over);
            if (z1 - z0 <= R.height + 2 * over) p.y += Mathf.Max(0, R.yMin - over - z0) - Mathf.Max(0, z1 - R.yMax - over);
            var w = Rot(p.x, p.y, best.lyaw);
            pose.pos = new Vector3(best.lpos.x + w.x, best.lpos.y + hi.surfaceTop, best.lpos.z + w.y);
            pose.host = best;
            return true;
        }

        /// <summary>The piece standing on a host's top, if any (by where it is: tops are not stored in the save).</summary>
        public static bool IsOn(SidFurniture piece, SidFurniture host)
        {
            var hi = host ? host.Item : null; if (hi == null || !hi.IsHost || !piece || piece == host || piece.home != host.home) return false;
            if (Mathf.Abs(piece.lpos.y - (host.lpos.y + hi.surfaceTop)) > 0.03f) return false;
            var hl = Rot(piece.lpos.x - host.lpos.x, piece.lpos.z - host.lpos.z, -host.lyaw);
            var r = hi.surfaceRect;
            return hl.x > r.xMin - 0.1f && hl.x < r.xMax + 0.1f && hl.y > r.yMin - 0.1f && hl.y < r.yMax + 0.1f;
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
            if (pose.pos.y + b.max.y > ceil - 0.02f) return "Too tall to fit under the ceiling";
            switch (pose.mount)
            {
                case "wall":
                {
                    if (pose.wall < 0 || pose.wall >= L.walls.Count) return "Hang it on a wall";
                    var w = L.walls[pose.wall]; var dir = Dir(w);
                    float sign = Vector2.Dot(Rot(1, 0, pose.yaw), dir) >= 0 ? 1 : -1;
                    float s = Vector2.Dot(XZ(pose.pos) - w.a, dir);
                    float lo = s + (sign > 0 ? b.min.x : -b.max.x), hi = s + (sign > 0 ? b.max.x : -b.min.x);
                    float y0 = pose.pos.y + b.min.y, y1 = pose.pos.y + b.max.y;
                    if (lo < 0.01f || hi > w.Length - 0.01f) return "Not enough wall here";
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
                    var host = pose.host; var hi = host ? host.Item : null;
                    if (hi == null || !hi.IsHost) return "Put it on a table, a shelf or a counter";
                    float rel = pose.yaw - host.lyaw;
                    var lp = Rot(pose.pos.x - host.lpos.x, pose.pos.z - host.lpos.z, -host.lyaw);
                    Corners(b, new Vector3(lp.x, 0, lp.y), rel, Shrink, poly);
                    var R = hi.surfaceRect; const float over = 0.07f;
                    for (int k = 0; k < 4; k++)
                        if (poly[k].x < R.xMin - over || poly[k].x > R.xMax + over || poly[k].y < R.yMin - over || poly[k].y > R.yMax + over) return "Not enough room on the " + Lower(hi.name);
                    if (hi.clutter.width > 0) { RectPoly(hi.clutter, other); if (Overlap(poly, other)) return "Not enough room on the " + Lower(hi.name); }
                    break;
                }
                default:     // floor / rug
                {
                    Corners(b, pose.pos, pose.yaw, Shrink, poly);
                    for (int k = 0; k < 4; k++) if (!L.InsideRooms(poly[k])) return ctx.garden ? "Keep it inside the hedges" : "It doesn't fit inside the room";
                    for (int i = 0; i < L.walls.Count; i++) if (Crosses(L.walls[i].a, L.walls[i].b, poly)) return "It would poke through the wall";
                    if (pose.mount != "rug")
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
                float top = pose.pos.y + b.max.y;
                foreach (var o in L.overhead)
                    if (top > o.min.y) { RectPoly(Rect.MinMaxRect(o.min.x, o.min.z, o.max.x, o.max.z), other); if (Overlap(poly, other)) return "It would bump into the lamp or beam overhead"; }
            }
            var blocker = Blocker(ctx, it, b, pose, self, carried);
            if (blocker != null) return blocker;
            if (reach && pose.mount == "floor")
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

        /// <summary>Physics pass (walls, fixed fittings, other furniture), with the oriented model box.</summary>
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
                if (!f || f.home != ctx || f == self || f.mount != "floor" || (carried != null && carried.Contains(f))) continue;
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
