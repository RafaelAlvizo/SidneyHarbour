using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Marks the garden door built into a house interior (a guest copy of a room template must not keep one).</summary>
    public class SidGardenDoorTag : MonoBehaviour { }

    /// <summary>The garden door inside a house: a painted door with a glass light, set flush on a free stretch of the house's
    /// back wall (clear of doors, windows and the chore board), with "E · Go to the garden".  It leads to the house's full
    /// garden and the garden's door leads back here.  The spot comes from the interior plan alone, so the owner's house and
    /// every visitor's copy of it put the door in the same place; the strip in front of it is kept clear for decorating.</summary>
    public static class SidGardenDoor
    {
        public const float Width = 1.0f, Height = 2.12f;

        public sealed class Placed
        {
            public GameObject go;
            public SidInteractable use;
            public Transform arrive;                 // just inside, facing into the room (where the garden's door lets you in)
            public Rect keep; public bool hasKeep;
            public SidFixedDecor fixedDecor; public bool hasFixed;
            public SidInteriorLayout layout;
            public readonly System.Collections.Generic.List<Renderer> renderers = new System.Collections.Generic.List<Renderer>();
        }

        struct Spot { public int wall; public float along; public Vector2 point, inward, dir; public float score; }

        /// <summary>The best stretch of wall: the back wall first (the one facing the front door), a long free run of it, in
        /// the middle of a room; never over a door or window or in front of another door.</summary>
        static readonly Vector2[] doorPoly = new Vector2[4], itemPoly = new Vector2[4];
        /// <summary>Does furniture stand in front of (or hang on the wall over) a door at this spot?</summary>
        static bool Furnished(SidHomeContext ctx, SidWallSeg w, Vector2 onWall, Vector2 dir, Vector2 inward, float half)
        {
            if (ctx.items == null) return false;
            doorPoly[0] = onWall - dir * half; doorPoly[1] = onWall + dir * half;
            doorPoly[2] = onWall + dir * half + inward * 1.2f; doorPoly[3] = onWall - dir * half + inward * 1.2f;
            foreach (var it in ctx.items)
            {
                if (it == null || !it.local || it.mount == "rug") continue;
                var info = SidCatalog.Get(it.item); if (info == null) continue;
                if (it.mount == "wall")
                {
                    var p = new Vector2(it.lx, it.lz);
                    float d = Mathf.Abs(Vector2.Dot(p - w.a, inward)), along = Vector2.Dot(p - onWall, dir);
                    if (d < 0.35f && Mathf.Abs(along) < half + Mathf.Max(info.box.extents.x, 0.3f)) return true;
                    continue;
                }
                SidDecorPlacement.Corners(info.box, it.LocalPos, it.lyaw, -0.05f, itemPoly);
                if (SidDecorPlacement.Overlap(doorPoly, itemPoly)) return true;
            }
            return false;
        }

        static Spot? Choose(SidHomeContext ctx) => Choose(ctx, true) ?? Choose(ctx, false);
        static Spot? Choose(SidHomeContext ctx, bool strict)
        {
            var L = ctx.layout; if (!L) return null;
            float half = Width / 2 + 0.12f;
            float zMax = float.MinValue;
            foreach (var w in L.walls) zMax = Mathf.Max(zMax, Mathf.Max(w.a.y, w.b.y));
            Spot? best = null;
            for (int wi = 0; wi < L.walls.Count; wi++)
            {
                var w = L.walls[wi];
                float len = w.Length;
                if (len < Width + 0.5f || w.height > 0 && w.height < Height + 0.1f) continue;
                var inward = w.inward.normalized; var dir = (w.b - w.a).normalized;
                // the back wall of the house faces the front door (its inside looks towards -z); an outside wall beats a partition
                bool back = inward.y < -0.7f;
                bool outer = back && Mathf.Abs(Mathf.Max(w.a.y, w.b.y) - zMax) < 0.3f;
                float baseScore = outer ? 0 : back ? 4 : Mathf.Abs(inward.x) > 0.7f ? 10 : 30;
                for (float s = half + 0.1f; s <= len - half - 0.1f; s += 0.1f)
                {
                    float lo = s - half, hi = s + half;
                    bool blocked = false;
                    if (w.openings != null)
                        foreach (var op in w.openings)
                            if (hi > op.from - (op.door ? 0.5f : 0.15f) && lo < op.to + (op.door ? 0.5f : 0.15f) && op.bottom < Height) { blocked = true; break; }
                    if (blocked) continue;
                    var onWall = w.a + dir * s;
                    var front = onWall + inward * 0.6f;
                    if (!L.InsideRooms(front, 0.2f) || !L.InsideRooms(onWall + inward * 1.1f, 0.2f)) continue;
                    // not in front of another wall's door (a doorway round the corner)
                    for (int wj = 0; wj < L.walls.Count && !blocked; wj++)
                    {
                        if (wj == wi || L.walls[wj].openings == null) continue;
                        var o = L.walls[wj]; var od = (o.b - o.a).normalized;
                        foreach (var op in o.openings)
                        {
                            if (!op.door) continue;
                            var mid = o.a + od * ((op.from + op.to) / 2);
                            if (Vector2.Distance(mid, front) < 1.2f) { blocked = true; break; }
                        }
                    }
                    if (blocked) continue;
                    if (strict && Furnished(ctx, w, onWall, dir, inward, half)) continue;     // never behind a counter or a bed
                    float score = baseScore + Mathf.Abs(s - len / 2) * 0.08f;
                    if (best == null || score < best.Value.score)
                        best = new Spot { wall = wi, along = s, point = onWall, inward = inward, dir = dir, score = score };
                }
            }
            return best;
        }

        /// <summary>Put the garden door into a house's interior.  Call before the house context is registered, so the chore
        /// board (which avoids extraFixed spans) hangs elsewhere.</summary>
        public static Placed Place(SidHomeContext ctx, string ownerLabel)
        {
            if (ctx == null || !ctx.frame || !ctx.layout) return null;
            var spot = Choose(ctx);
            if (spot == null) { Debug.LogWarning("garden: no free wall for the garden door in " + ctx.id); return null; }
            var s = spot.Value; var L = ctx.layout;
            var p = new Placed { layout = L };
            var parent = ctx.furnitureRoot ? ctx.furnitureRoot : ctx.frame;
            var go = new GameObject("Garden door");
            go.transform.SetParent(parent, true);
            var inwardW = ctx.frame.TransformDirection(new Vector3(s.inward.x, 0, s.inward.y)).normalized;
            go.transform.SetPositionAndRotation(ctx.ToWorld(new Vector3(s.point.x, 0, s.point.y)) + inwardW * 0.004f, Quaternion.LookRotation(-inwardW, Vector3.up));
            go.AddComponent<SidGardenDoorTag>();
            go.AddComponent<SidRoomFixture>().probe = new Vector3(0, 0.5f, -0.4f);
            p.go = go;

            var mesh = SidGardenMesh.Show(go.transform, "Garden door mesh", DoorMesh(), SidGardenMesh.Toy);
            p.renderers.Add(mesh.GetComponent<Renderer>());

            var use = new GameObject("Go to the garden"); use.transform.SetParent(go.transform, false);
            use.transform.localPosition = new Vector3(0, 1.0f, -0.55f);
            var it = use.AddComponent<SidInteractable>();
            it.kind = SidKind.Door; it.id = "garden_door"; it.verb = "Go to the garden"; it.label = ""; it.key = "E"; it.radius = 1.6f; it.interior = true;
            it.available = () => !SidDecor.Active && it.target != null;
            p.use = it;
            p.arrive = new GameObject("Back from the garden").transform;
            p.arrive.SetParent(go.transform, false);
            p.arrive.localPosition = new Vector3(0, 0.05f, -0.95f);
            p.arrive.rotation = Quaternion.LookRotation(inwardW, Vector3.up);

            // keep it: nothing hangs over it, nothing stands in front of it, and it cuts away with its wall when decorating
            float halfW = Width / 2 + 0.12f;
            p.fixedDecor = new SidFixedDecor { wall = s.wall, from = s.along - halfW, to = s.along + halfW, bottom = 0, top = Height + 0.12f };
            ctx.extraFixed.Add(p.fixedDecor); p.hasFixed = true;
            var c0 = s.point - s.dir * halfW; var c1 = s.point + s.dir * halfW + s.inward * 1.1f;
            p.keep = Rect.MinMaxRect(Mathf.Min(c0.x, c1.x), Mathf.Min(c0.y, c1.y), Mathf.Max(c0.x, c1.x), Mathf.Max(c0.y, c1.y));
            L.keepClear.Add(p.keep); p.hasKeep = true;
            foreach (var r in p.renderers) { L.wallRenderers.Add(r); L.wallRendererInward.Add(new Vector3(s.inward.x, 0, s.inward.y)); }
            Debug.Log("garden: door to " + ownerLabel + " garden in " + ctx.id + " on wall " + s.wall + " at " + s.along.ToString("0.0") + " m");
            return p;
        }

        /// <summary>The door itself (local -z is the side you open it from): frame, a sage panel with a glass light, a wreath,
        /// a brass knob and a mat.  The garden's side of the house shows the same door.</summary>
        public static Mesh DoorMesh()
        {
            // the door: its frame, a sage panel with a glass light and a brass knob, a mat in front (local -z is the room)
            var m = new SidGardenMesh();
            Color frame = new Color(0.96f, 0.94f, 0.88f), panel = new Color(0.55f, 0.68f, 0.52f), glass = new Color(0.7f, 0.84f, 0.9f), brass = new Color(0.85f, 0.7f, 0.35f);
            m.Box(new Vector3(-(Width / 2 + 0.05f), Height / 2 + 0.03f, -0.03f), new Vector3(0.1f, Height + 0.06f, 0.06f), frame);
            m.Box(new Vector3(Width / 2 + 0.05f, Height / 2 + 0.03f, -0.03f), new Vector3(0.1f, Height + 0.06f, 0.06f), frame);
            m.Box(new Vector3(0, Height + 0.06f, -0.03f), new Vector3(Width + 0.2f, 0.1f, 0.06f), frame);
            m.Box(new Vector3(0, Height / 2, -0.025f), new Vector3(Width, Height, 0.04f), panel);
            m.Box(new Vector3(0, Height * 0.7f, -0.05f), new Vector3(Width * 0.62f, Height * 0.36f, 0.012f), glass);
            m.Box(new Vector3(0, Height * 0.7f, -0.056f), new Vector3(0.03f, Height * 0.36f, 0.012f), frame);
            m.Box(new Vector3(0, Height * 0.7f, -0.056f), new Vector3(Width * 0.62f, 0.03f, 0.012f), frame);
            m.Box(new Vector3(0, Height * 0.28f, -0.05f), new Vector3(Width * 0.62f, Height * 0.28f, 0.012f), Color.Lerp(panel, Color.white, 0.12f));
            m.Blob(new Vector3(Width * 0.36f, Height * 0.48f, -0.08f), 0.035f, brass);
            // a wreath of leaves on the glass and a little flowered mat: the way out to the garden
            for (int k = 0; k < 10; k++) { float a = k * Mathf.PI / 5; m.Blob(new Vector3(Mathf.Cos(a) * 0.14f, Height * 0.7f + Mathf.Sin(a) * 0.14f, -0.07f), 0.045f, k % 3 == 0 ? new Color(0.92f, 0.5f, 0.55f) : new Color(0.4f, 0.62f, 0.36f)); }
            m.Box(new Vector3(0, 0.008f, -0.45f), new Vector3(0.9f, 0.016f, 0.55f), new Color(0.78f, 0.62f, 0.42f));
            return m.Build("Garden door");
        }

        /// <summary>Take the door out again (the house went, or moved): its wall spot and walkway are free again.</summary>
        public static void Remove(SidHomeContext ctx, Placed p)
        {
            if (p == null) return;
            var L = p.layout;
            if (L)
            {
                if (p.hasKeep) L.keepClear.Remove(p.keep);
                for (int i = L.wallRenderers.Count - 1; i >= 0; i--)
                    if (!L.wallRenderers[i] || p.renderers.Contains(L.wallRenderers[i]))
                    {
                        L.wallRenderers.RemoveAt(i);
                        if (i < L.wallRendererInward.Count) L.wallRendererInward.RemoveAt(i);
                    }
            }
            if (p.hasFixed) ctx?.extraFixed.Remove(p.fixedDecor);
            p.hasKeep = p.hasFixed = false;
            if (p.go) { p.go.SetActive(false); Object.Destroy(p.go); }
        }
    }
}
