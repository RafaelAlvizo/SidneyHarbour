using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The garden as the town sees it: a small walled garden in the house's own yard, drawn from the same garden
    /// record as the full garden behind the garden door.  It never leaves the lot: it takes the largest clear rectangle of
    /// the lot's lawn (on most lots, which are only 13.2 m deep, that is the front garden beside the porch), keeping off the
    /// house, its porch and steps, the front path, a driveway, the mailbox, a back door, the lot's fences and the pavement and
    /// anything already standing there, and it never grows when the garden is expanded.  Inside a low clipped hedge with a white gate it shows a
    /// simplified selection: as many beds as fit (the ones furthest along first, so ripe crops and blooms show), a fruit
    /// tree if one grows, and the most striking of the garden's ornaments, all at a smaller scale.  Shaggy hedges, thirsty
    /// beds, weeds and wilting show here too.  No colliders: it is a picture of the garden, not a second one.</summary>
    public class SidGardenYard : MonoBehaviour
    {
        [System.NonSerialized] public SidHomeGarden.Garden rec;
        public SidHousePlot plot, site; public SidHouseType type;
        public bool hasRoom;                        // a clear patch of lawn was found
        public Rect rect;                           // in site space (x across the lot, z towards the street)
        public float width, depth;                  // the yard frame's size (x across, z away from the house)
        public int shownBeds, shownTrees, shownDecor;
        /// <summary>Every piece's footprint corners in world space (checks: all inside the lot, none on the house).</summary>
        public readonly List<Vector3> corners = new List<Vector3>();
        Transform content;
        const float Cell = 0.5f, BedSide = 0.82f, BedPitch = 1.08f, Scale = 0.62f, Hedge = 0.3f;
        static readonly int Mask = ~((1 << 2) | (1 << 4) | (1 << 8));

        public static SidGardenYard Attach(Transform houseRoot, SidHomeGarden.Garden rec, SidHousePlot plot, SidHouseType type)
        {
            if (!houseRoot || plot == null || type == null) return null;
            var old = houseRoot.GetComponentInChildren<SidGardenYard>(true);
            if (old) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
            var go = new GameObject("Garden (yard view)");
            go.transform.SetParent(houseRoot, true);
            var y = go.AddComponent<SidGardenYard>();
            y.rec = rec; y.plot = plot; y.type = type; y.site = plot.Site(type);
            y.Measure(houseRoot);
            y.Refresh();
            return y;
        }

        // ------------------------------------------------------------ where it goes
        void Measure(Transform houseRoot)
        {
            var found = Find(houseRoot, plot, site, type, out var r, out var gateNormal);
            hasRoom = found;
            if (!found) { Debug.Log("garden: no clear lawn for the yard garden on " + plot.id); return; }
            // the yard frame: its -z edge (the gate) faces the house's front steps; x runs along that edge
            bool alongX = Mathf.Abs(gateNormal.x) > 0.5f;
            width = Mathf.Min(alongX ? r.height : r.width, 9f); depth = Mathf.Min(alongX ? r.width : r.height, 7f);
            // keep the gate edge where it was when the far side is trimmed
            var c = r.center;
            if (alongX) c.x += gateNormal.x * ((r.width - depth) / 2); else c.y += gateNormal.y * ((r.height - depth) / 2);
            rect = alongX ? new Rect(c.x - depth / 2, c.y - width / 2, depth, width) : new Rect(c.x - width / 2, c.y - depth / 2, width, depth);
            var s = site;
            var centre = s.World(c.x, c.y);
            centre.y = SidHouseGrounding.Height(centre, s.groundY);
            var inward = s.Right * -gateNormal.x + s.Forward * -gateNormal.y;
            transform.SetPositionAndRotation(centre, Quaternion.LookRotation(inward, Vector3.up));
        }

        static Rect Span(Vector2 a, Vector2 b) => Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        static Rect Grow(Rect r, float m) => Rect.MinMaxRect(r.xMin - m, r.yMin - m, r.xMax + m, r.yMax + m);

        /// <summary>The largest clear rectangle of this lot's lawn for a yard garden, in site space, and which of its edges faces
        /// the house's front steps (the gate goes there).  Clear: off the house (its walls, porch, steps and posts, with half a
        /// metre to spare), the front path, a driveway, the mailbox and a back door; inside the lot with a margin from its
        /// fences and the pavement; on level lawn with nothing standing on it.</summary>
        public static bool Find(Transform houseRoot, SidHousePlot plot, SidHousePlot site, SidHouseType t, out Rect best, out Vector2 gateNormal) => Find(houseRoot, plot, site, t, null, out best, out gateNormal);
        /// <summary>...as if the house standing under <paramref name="seeThrough"/> weren't there (checks: a lot measured for
        /// a house type other than the one standing on it).</summary>
        public static bool Find(Transform houseRoot, SidHousePlot plot, SidHousePlot site, SidHouseType t, Transform seeThrough, out Rect best, out Vector2 gateNormal)
        {
            best = default; gateNormal = new Vector2(0, -1);
            if (site == null || t == null) return false;
            Physics.SyncTransforms();
            var s = site;
            float front = s.FrontZ(t);
            Vector2 M(float x, float z) => new Vector2(x - t.BodyCentreX, z + front);       // model space to site space
            var solid = new List<Rect>();
            foreach (var b in t.colliders) solid.Add(Grow(Span(M(b.min.x, b.min.z), M(b.max.x, b.max.z)), 0.35f));
            solid.Add(Grow(Span(M(t.bodyMin.x, t.bodyMin.z), M(t.bodyMax.x, t.bodyMax.z)), 0.4f));
            float street = s.size.y / 2 + 1;
            solid.Add(Span(M(t.StepsCentreX - 0.7f, t.stepsFront - 0.2f), new Vector2(t.StepsCentreX - t.BodyCentreX + 0.7f, street)));
            if (t.HasDrive) solid.Add(Span(M(t.drive.x - 0.45f, t.drive.z - 0.3f), new Vector2(t.drive.y - t.BodyCentreX + 0.45f, street)));
            solid.Add(Span(new Vector2(-1.35f - 0.65f, s.size.y / 2 - 1.1f), new Vector2(-1.35f + 0.65f, street)));      // the mailbox post
            Vector2? back = null;
            if (t.hasBackDoor) back = M(t.backDoor.x, t.backDoor.y);
            float x0 = -s.size.x / 2 + 0.5f, x1 = s.size.x / 2 - 0.5f, z0 = -s.size.y / 2 + 0.45f, z1 = s.size.y / 2 - 0.7f;
            int nx = Mathf.FloorToInt((x1 - x0) / Cell), nz = Mathf.FloorToInt((z1 - z0) / Cell);
            if (nx < 4 || nz < 3) return false;
            var free = new bool[nx, nz];
            var hidden = new List<Bounds>();
            foreach (var go in plot.existingYard.Concat(plot.buildOnlyYard).Concat(plot.pairYard))
                if (go && go.activeInHierarchy) foreach (var r in go.GetComponentsInChildren<Renderer>()) hidden.Add(r.bounds);
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    var c = new Vector2(x0 + (i + 0.5f) * Cell, z0 + (j + 0.5f) * Cell);
                    var cell = new Rect(c.x - Cell / 2, c.y - Cell / 2, Cell, Cell);
                    bool blocked = false;
                    foreach (var r in solid) if (r.Overlaps(cell)) { blocked = true; break; }
                    if (blocked) continue;
                    if (back.HasValue && Vector2.Distance(back.Value, c) < 2.3f) continue;
                    if (!Clear(s, c, houseRoot, hidden, seeThrough)) continue;
                    free[i, j] = true;
                }
            // the best rectangle of clear cells (row by row histogram): at least 1.6 x 1.3 m, the area counting for less the
            // narrower it is (a 3 x 3 m patch beats a 1.5 x 7 m strip down the side of the house)
            var h = new int[nx]; float bestArea = 0; RectInt cells = default;
            for (int j = 0; j < nz; j++)
            {
                for (int i = 0; i < nx; i++) h[i] = free[i, j] ? h[i] + 1 : 0;
                for (int i = 0; i < nx; i++)
                {
                    int minH = int.MaxValue;
                    for (int k = i; k < nx && h[k] > 0; k++)
                    {
                        minH = Mathf.Min(minH, h[k]);
                        int w = k - i + 1;
                        float a = w * Cell, b = minH * Cell, narrow = Mathf.Min(a, b);
                        float area = Mathf.Min(a, 9f) * Mathf.Min(b, 9f) * Mathf.Min(1f, narrow / 2.6f);
                        if (area > bestArea && Mathf.Max(a, b) >= 1.6f && narrow >= 1.3f) { bestArea = area; cells = new RectInt(i, j - minH + 1, w, minH); }
                    }
                }
            }
            if (bestArea == 0) return false;
            best = new Rect(x0 + cells.x * Cell, z0 + cells.y * Cell, cells.width * Cell, cells.height * Cell);
            // the gate faces the house's front steps
            var door = M(t.doorLocal.x, t.stepsFront);
            var dir = door - best.center;
            var normals = new[] { new Vector2(-1, 0), new Vector2(1, 0), new Vector2(0, -1), new Vector2(0, 1) };
            float bestDot = float.MinValue;
            foreach (var n in normals) { float d = Vector2.Dot(n, dir); if (d > bestDot) { bestDot = d; gateNormal = n; } }
            return true;
        }

        static readonly RaycastHit[] hits = new RaycastHit[12];
        static readonly Collider[] over = new Collider[16];
        static bool Clear(SidHousePlot s, Vector2 c, Transform houseRoot, List<Bounds> hidden, Transform seeThrough)
        {
            foreach (var o in new[] { Vector2.zero, new Vector2(-0.18f, -0.18f), new Vector2(0.18f, 0.18f), new Vector2(-0.18f, 0.18f), new Vector2(0.18f, -0.18f) })
            {
                var w = s.World(c.x + o.x, c.y + o.y, s.groundY + 6);
                int n = Physics.RaycastNonAlloc(w, Vector3.down, hits, 12, Mask, QueryTriggerInteraction.Ignore);
                float nearest = float.MaxValue; Collider top = null; float y = 0;
                for (int k = 0; k < n; k++)
                {
                    var col = hits[k].collider; if (!col || Ignore(col) || seeThrough && col.transform.IsChildOf(seeThrough)) continue;
                    if (hits[k].distance < nearest) { nearest = hits[k].distance; top = col; y = hits[k].point.y; }
                }
                if (!top) return false;
                if (houseRoot && top.transform.IsChildOf(houseRoot)) return false;
                if (!SidHouseGrounding.IsGround(top)) return false;
                if (Mathf.Abs(y - s.groundY) > 0.45f) return false;
                foreach (var b in hidden) if (w.x > b.min.x - 0.1f && w.x < b.max.x + 0.1f && w.z > b.min.z - 0.1f && w.z < b.max.z + 0.1f) return false;
            }
            var mid = s.World(c.x, c.y, s.groundY + 1.1f);
            int m = Physics.OverlapBoxNonAlloc(mid, new Vector3(Cell / 2, 0.85f, Cell / 2), over, Quaternion.Euler(0, s.yaw, 0), Mask, QueryTriggerInteraction.Ignore);
            for (int k = 0; k < m; k++) if (over[k] && !Ignore(over[k]) && !(seeThrough && over[k].transform.IsChildOf(seeThrough)) && !SidHouseGrounding.IsGround(over[k])) return false;
            return true;
        }
        static bool Ignore(Collider c) => c is CharacterController || c.GetComponentInParent<SidPlayer>() || c.GetComponentInParent<SidNPC>() || c.GetComponentInParent<SidNetPlayer>();

        // ------------------------------------------------------------ what shows
        /// <summary>Redraw from the garden record.</summary>
        public void Refresh()
        {
            if (content) { content.gameObject.SetActive(false); Destroy(content.gameObject); }
            corners.Clear(); shownBeds = shownTrees = shownDecor = 0;
            if (!hasRoom || rec == null || rec.data == null) return;
            content = new GameObject("Yard garden").transform; content.SetParent(transform, false);
            var g = rec.data;
            bool shaggy = SidGardenRules.HedgesOvergrown(g), raining = SidHomeGarden.Raining;
            float W = width, D = depth;
            var m = new SidGardenMesh();

            // a low clipped hedge all round, a white arched gate in the middle of the side facing the house
            float hh = shaggy ? 0.66f : 0.5f, hd = Hedge;          // (shaggy: taller and sprouting, the same footprint)
            var rng = new System.Random(rec.key.GetHashCode() & 0xffff);
            void Run(Vector3 a, Vector3 b)
            {
                float len = Vector3.Distance(a, b); if (len < 0.2f) return;
                var dir = (b - a) / len; var q = Quaternion.LookRotation(dir);
                int pieces = Mathf.Max(1, Mathf.RoundToInt(len / 0.8f)); float seg = len / pieces;
                for (int i = 0; i < pieces; i++)
                {
                    var at = a + dir * (seg * (i + 0.5f)); at.y = Lift(at);
                    m.Box(at + new Vector3(0, hh * 0.45f, 0), new Vector3(hd, hh * 0.9f, seg * 1.01f), SidGardenMesh.Hedge, q);
                    m.Blob(at + new Vector3(0, hh * 0.9f, 0), new Vector3(hd * 0.55f, 0.1f, seg * 0.55f), Color.Lerp(SidGardenMesh.Hedge, Color.white, 0.1f), q);
                    if (shaggy) m.Cone(at + new Vector3(0, hh, 0), at + new Vector3(((float)rng.NextDouble() - 0.5f) * 0.25f, hh + 0.22f, ((float)rng.NextDouble() - 0.5f) * 0.25f), 0.05f, new Color(0.38f, 0.56f, 0.28f), 4);
                }
            }
            float ex = W / 2 - hd / 2, ez = D / 2 - hd / 2, gate = 0.5f;
            Run(new Vector3(-ex, 0, -ez), new Vector3(-gate, 0, -ez));
            Run(new Vector3(gate, 0, -ez), new Vector3(ex, 0, -ez));
            Run(new Vector3(-ex, 0, ez), new Vector3(ex, 0, ez));
            Run(new Vector3(-ex, 0, -ez), new Vector3(-ex, 0, ez));
            Run(new Vector3(ex, 0, -ez), new Vector3(ex, 0, ez));
            var gy = Lift(new Vector3(0, 0, -ez));
            foreach (var post in new[] { -1f, 1f }) m.Box(new Vector3(post * (gate + 0.02f), gy + 0.6f, -ez), new Vector3(0.08f, 1.2f, 0.08f), SidGardenMesh.Picket);
            m.Box(new Vector3(0, gy + 1.22f, -ez), new Vector3(2 * gate + 0.2f, 0.08f, 0.12f), SidGardenMesh.Picket);
            for (int k = 0; k < 6; k++) m.Blob(new Vector3(-gate + k * 0.2f, gy + 1.28f, -ez), 0.07f, k % 2 == 0 ? new Color(0.4f, 0.62f, 0.36f) : new Color(0.93f, 0.55f, 0.62f));
            { var st = new Vector3(0, 0, -ez + hd / 2 + 0.22f); st.y = Lift(st) + 0.012f; m.Box(st, new Vector3(0.5f, 0.03f, 0.36f), new Color(0.82f, 0.77f, 0.69f)); }   // a stepping stone at the gate
            Corner(new Vector3(-W / 2, 0, -D / 2)); Corner(new Vector3(W / 2, 0, -D / 2)); Corner(new Vector3(-W / 2, 0, D / 2)); Corner(new Vector3(W / 2, 0, D / 2));

            // inside: a block of beds from the gate, and along the far side a fruit tree and the garden's best ornaments
            float ix0 = -W / 2 + hd + 0.12f, ix1 = W / 2 - hd - 0.12f, iz0 = -D / 2 + hd + 0.12f, iz1 = D / 2 - hd - 0.12f;
            float innerW = ix1 - ix0, innerD = iz1 - iz0;
            var planted = g.plants.Where(p => p != null && SidGardenRules.FindSpot(g.level, p.spot, out var sp) && !sp.tree).ToList();
            var trees = g.plants.Where(p => p != null && SidGardenRules.FindSpot(g.level, p.spot, out var sp) && sp.tree && SidGardenRules.Get(p.crop) != null).ToList();
            var decor = g.decor.Where(d => d != null && SidHome.I && SidHome.I.Prefab(d.item)).OrderByDescending(d => Weight(d)).ToList();
            // ripe and grown first, then the rest by bed (a stable order, so the yard doesn't shuffle as things grow)
            planted.Sort((a, b) => { int sa = Rank(a), sb = Rank(b); return sa != sb ? sb - sa : a.spot - b.spot; });
            // a narrow yard gets smaller beds (and smaller plants in them) rather than none
            float side = Mathf.Min(BedSide, innerW);
            if (Mathf.FloorToInt((innerW + 0.26f) / (BedSide + 0.26f)) < 2 && innerW >= 1.36f) side = Mathf.Min(BedSide, (innerW - 0.26f) / 2);   // two smaller beds side by side beat one
            float pitch = side + 0.26f, sc = Scale * side / BedSide;
            bool extras = trees.Count > 0 || decor.Count > 0;
            // along the far hedge: a strip for a fruit tree and ornaments, when that still leaves a row of beds
            float backD = extras ? Mathf.Clamp(innerD * 0.42f, 0.8f, 1.5f) : 0;
            if (backD > 0 && innerD - backD < side) backD = innerD - side - 0.05f;
            if (backD < 0.7f) backD = 0;
            int cols = side < 0.45f ? 0 : Mathf.Max(0, Mathf.FloorToInt((innerW + 0.26f) / pitch)), rows = side < 0.45f ? 0 : Mathf.Max(0, Mathf.FloorToInt((innerD - backD + 0.26f) / pitch));
            float sx = (ix0 + ix1) / 2 - (cols * pitch - 0.26f) / 2 + side / 2;
            var bedSpots = new List<Vector3>();
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) bedSpots.Add(new Vector3(sx + c * pitch, 0, iz0 + side / 2 + r * pitch));
            bedSpots = bedSpots.OrderBy(p => p.z).ThenBy(p => Mathf.Abs(p.x)).ToList();
            int seed = rec.key.GetHashCode() & 0xffff;
            for (int i = 0; i < bedSpots.Count && i < planted.Count; i++)
            {
                var c = bedSpots[i]; c.y = Lift(c);
                var p = planted[i];
                bool wet = (p.watered || raining) && SidGardenRules.Get(p.crop) != null;
                m.Bed(c, side, wet, sc);
                float top = c.y + SidGardenMesh.BedTop(sc);
                if (p.weeds > 0) m.Weeds(new Vector3(c.x, 0, c.z), side, p.weeds, top, p.spot + g.nights, sc);
                m.Plant(new Vector3(c.x, 0, c.z), side, p, seed, top, sc);
                Corner(c + new Vector3(-side / 2, 0, -side / 2)); Corner(c + new Vector3(side / 2, 0, side / 2));
                shownBeds++;
            }
            if (backD > 0)
            {
                float x = ix0, zc = iz1 - backD / 2;
                float tw = Mathf.Min(1.2f, innerW * (decor.Count > 0 ? 0.45f : 1f), backD);      // (leave room for an ornament)
                if (trees.Count > 0 && tw >= 0.7f)
                {
                    var c = new Vector3(x + tw / 2, 0, zc); c.y = Lift(c);
                    var p = trees.OrderByDescending(Rank).First();
                    m.TreeSpot(c, tw * 0.42f, p.watered || raining, Scale * tw / 1.2f);
                    m.Plant(new Vector3(c.x, 0, c.z), tw * 0.67f, p, seed, c.y + 0.03f, 0.7f * tw / 1.2f);
                    Corner(c + new Vector3(-tw / 2, 0, -tw / 2)); Corner(c + new Vector3(tw / 2, 0, tw / 2));
                    shownTrees = 1; x += tw + 0.15f;
                }
                // ornaments, the most striking first, side by side along the far hedge (scaled down to fit)
                foreach (var d in decor)
                {
                    var b = SidHome.ModelBounds(d.item);
                    float full = Mathf.Max(0.1f, Mathf.Max(b.size.x, b.size.z));
                    float ds = Mathf.Min(Scale, Mathf.Min(backD, ix1 - x) / full);
                    if (ds < 0.3f) { if (ix1 - x < 0.4f) break; continue; }
                    float fw = full * ds;
                    var c = new Vector3(x + fw / 2, 0, zc); c.y = Lift(c);
                    var copy = SidGardenSpace.Prop(SidHome.I.Prefab(d.item), content, c, d.lyaw, Vector3.one * ds, true);
                    if (copy) { shownDecor++; Corner(c + new Vector3(-fw / 2, 0, -fw / 2)); Corner(c + new Vector3(fw / 2, 0, fw / 2)); }
                    x += fw + 0.15f;
                    if (shownDecor >= 4) break;
                }
            }
            SidGardenMesh.Show(content, "Yard garden mesh", m.Build("Yard garden"), SidGardenMesh.Toy);
        }

        static int Rank(SidGardenPlant p)
        {
            int st = SidGardenRules.Stage(p);
            return st < 0 ? (p.weeds > 0 ? -1 : -2) : st;
        }
        /// <summary>How much an ornament says about a garden: fountains and trees first, then statues and seats.</summary>
        static float Weight(SidPlaced d)
        {
            var it = SidCatalog.Get(d.item); var b = SidHome.ModelBounds(d.item);
            float w = b.size.x * b.size.z + b.size.y * 0.5f;
            if (it != null && (it.name ?? "").Contains("Fountain")) w += 10;
            if (it != null && it.group == "plants") w += 2;
            return w;
        }

        /// <summary>The lawn's height under a yard point (yard frame, relative to the yard's centre).</summary>
        float Lift(Vector3 local)
        {
            var w = transform.TransformPoint(new Vector3(local.x, 0, local.z));
            return SidHouseGrounding.Height(w + Vector3.up * 0.01f, transform.position.y) - transform.position.y;
        }
        void Corner(Vector3 local) => corners.Add(transform.TransformPoint(new Vector3(local.x, 0, local.z)));
    }
}
