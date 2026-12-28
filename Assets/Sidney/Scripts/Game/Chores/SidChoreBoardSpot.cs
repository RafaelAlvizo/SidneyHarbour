using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Hangs a chore board on a wall of every home that is yours (the starter cottage or your plot house; not a
    /// friend's house you are visiting).  The board is a cork board with paper notes that mirror today's list (ticked
    /// notes get a green check), and walking up to it shows "E · Check · Chore board (2/5)".  It always hangs in the living
    /// room (SH-088, every house model), fixed to the wall: it is no furniture and decorating cannot move it.  It goes on the free stretch
    /// of that room's walls nearest the front door that the view from the door looks at (never the front wall, which the doll's-house
    /// view takes away): clear of doors, windows, pictures and tall furniture.  The spot is then kept free
    /// (decorating can't hang a picture over it or park furniture in front of it).  Added by SidHome.</summary>
    public class SidChoreBoardSpot : MonoBehaviour
    {
        public const float BoardW = 0.96f, BoardH = 0.72f, CentreY = 1.42f;

        sealed class Placed
        {
            public SidHomeContext ctx;
            public GameObject go;
            public SidInteractable spot;
            public bool hasKeep; public Rect keep;
            public SidFixedDecor fixedDecor;
            public readonly List<Renderer> renderers = new List<Renderer>();
            public Texture2D tex;
            public Material face, frame;
        }

        readonly Dictionary<string, Placed> boards = new Dictionary<string, Placed>();
        public static SidChoreBoardSpot I;

        void Awake()
        {
            I = this;
            SidHomes.Registered += OnRegistered;
            SidHomes.Changed += OnHomesChanged;
            SidChores.Changed += Repaint;
            SidGame.Handlers[SidKind.Chores] = t => SidChoreBoard.Open(t);
        }

        void OnDestroy()
        {
            SidHomes.Registered -= OnRegistered;
            SidHomes.Changed -= OnHomesChanged;
            SidChores.Changed -= Repaint;
            SidGame.Handlers.Remove(SidKind.Chores);
            foreach (var id in boards.Keys.ToList()) Remove(id);
            if (I == this) I = null;
        }

        /// <summary>A new town day (sleeping, or the clock running past 7 am) brings a new list: the notes on the wall
        /// and the prompt follow it without waiting for someone to open the board.</summary>
        int lastDay = -1; float dayClock;
        void Update()
        {
            if (boards.Count == 0 || (dayClock -= Time.unscaledDeltaTime) > 0) return;
            dayClock = 2;
            int day = SidSave.State != null ? SidSave.State.day : -1;
            if (day == lastDay) return;
            lastDay = day;
            SidChores.Today();          // a different day: picks the new list (and Changed repaints every board)
        }

        /// <summary>The board in a home (null if it has none).</summary>
        /// <summary>Checks: the board's own renderers in a home (none: no board).</summary>
        internal static List<Renderer> RenderersOf(SidHomeContext ctx) => I && ctx != null && I.boards.TryGetValue(ctx.id, out var p) && p.ctx == ctx ? p.renderers : new List<Renderer>();
        public static SidInteractable BoardOf(SidHomeContext ctx) => I && ctx != null && I.boards.TryGetValue(ctx.id, out var p) && p.ctx == ctx ? p.spot : null;

        // ------------------------------------------------------------------ the HUD card's shortcut
        bool fetching;
        /// <summary>Checks: the shortcut is still on its way to the board.</summary>
        public static bool Fetching => I && I.fetching;

        /// <summary>A chore on the HUD's "chores left" list was clicked: go to the board in the player's own home.  From the
        /// town (or a shop, or Town view) that is the front door's own way in, behind its fade; then the player walks up to
        /// the board and it opens, on <paramref name="chore"/>'s own card (how it is played, and Start) when one is named.
        /// False (with a word why) when there is no home yet or the player is in a car.</summary>
        public static bool GoToBoard(string chore = null)
        {
            var g = SidGame.I; var pl = SidPlayer.I;
            bool overview = g && g.Mode == SidGame.GameMode.Overview && SidTownOverview.Active;
            if (!I || !g || !pl || (g.Mode != SidGame.GameMode.Play && !overview) || I.fetching || SidTutorial.Active) return false;
            var h = SidHousing.I ? SidHousing.I.Mine : null;
            if (h == null || h.rising || !h.door || h.ctx == null)
            {
                SidHUD.I?.Toast("Your chore board hangs in your home. Move in first, then it’s one click away.", SidUI.Sea, 4);
                return false;
            }
            if (pl.InVehicle || pl.Aboard || pl.RidingIn || SidVehicle.Inside)
            {
                SidHUD.I?.Toast("Step out first, then click again to go to your chore board.", SidUI.Sea, 3.5f);
                return false;
            }
            I.StartCoroutine(I.Fetch(h, chore));
            return true;
        }

        System.Collections.IEnumerator Fetch(SidHousing.House h, string chore)
        {
            fetching = true;
            var g = SidGame.I; var pl = SidPlayer.I; var housing = SidHousing.I;
            if (g.Mode == SidGame.GameMode.Overview)
            {
                // (from Town view: back down to the character first, then the front door as from anywhere else)
                g.SetMode(SidGame.GameMode.Play);
                yield return null;
                if (!g || !pl || g.Mode != SidGame.GameMode.Play) { fetching = false; yield break; }
            }
            if (!housing.InsideHouse)
            {
                // through the front door, wherever the player is: the door's own fade covers the trip
                var from = SidRoom.Current;
                pl.Click.Stop();
                g.Interact(h.door);
                float arrive = Time.unscaledTime + 8;
                while (Time.unscaledTime < arrive && g && pl && !(housing.InsideHouse && g.Mode == SidGame.GameMode.Play)) yield return null;
                if (!g || !pl || !housing.InsideHouse) { fetching = false; yield break; }
                if (from && from != SidRoom.Current) from.Unload();         // (the shop the player was standing in)
                yield return new WaitForSecondsRealtime(.35f);
            }
            var board = BoardOf(h.ctx);
            if (!board || g.Mode != SidGame.GameMode.Play)
            {
                if (!board) SidHUD.I?.Toast("Your chore board is on the wall near the front door.", SidUI.Sea, 4);
                fetching = false; yield break;
            }
            // walk up to it, as a click on the board would; the player's own click or keys take the walk back
            if (pl.IsSeated) pl.Stand();
            pl.Click.GoUse(board);
            float until = Time.unscaledTime + 12, idle = 0;
            yield return null;
            while (Time.unscaledTime < until && g && pl && g.Mode == SidGame.GameMode.Play && !SidChoreBoard.IsOpen)
            {
                if (Input.GetMouseButtonDown(0) || Mathf.Abs(Input.GetAxisRaw("Horizontal")) > .1f || Mathf.Abs(Input.GetAxisRaw("Vertical")) > .1f)
                { fetching = false; yield break; }
                idle = pl.Click.Active ? 0 : idle + Time.unscaledDeltaTime;
                if (idle > .6f) break;
                yield return null;
            }
            // (another room of the house, or something in the way: the board opens all the same)
            if (g && g.Mode == SidGame.GameMode.Play && !SidChoreBoard.IsOpen && housing.InsideHouse) SidChoreBoard.Open(board);
            // the chore that was asked for (SH-068): one still to do today starts straight away (its hint line says what to
            // do); one already done shows its card, with how it is played and Start
            var entry = string.IsNullOrEmpty(chore) ? null : SidChoreCatalog.Get(chore);
            if (entry != null && SidChoreBoard.Current)
            {
                if (SidChores.IsToday(entry.id) && !SidChores.IsDone(entry.id)) SidChoreBoard.Current.Launch(entry);
                else SidChoreBoard.Current.Introduce(entry);
            }
            fetching = false;
        }

        void OnRegistered(SidHomeContext ctx)
        {
            if (ctx == null) return;
            Remove(ctx.id);
            if (ctx.guest || ctx.garden || !ctx.layout || !ctx.frame) return;
            try { Place(ctx); } catch (System.Exception e) { Debug.LogException(e); }
        }

        void OnHomesChanged()
        {
            foreach (var id in boards.Keys.ToList())
                if (!SidHomes.All.Contains(boards[id].ctx)) Remove(id);
        }

        void Remove(string id)
        {
            if (!boards.TryGetValue(id, out var p)) return;
            boards.Remove(id);
            var L = p.ctx != null ? p.ctx.layout : null;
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
            p.ctx?.extraFixed.Remove(p.fixedDecor);
            if (p.go) { p.go.SetActive(false); Destroy(p.go); }
            if (p.tex) Destroy(p.tex);
            if (p.face) Destroy(p.face);
            if (p.frame) Destroy(p.frame);
        }

        // ------------------------------------------------------------------ choosing the wall
        struct Spot { public int wall; public float along; public Vector2 point, inward, dir; public float score; }

        /// <summary>The best stretch of wall: free of openings, pictures and furniture, closest to the front door.</summary>
        /// <paramref name="room"/> (SH-088): only walls of this room of the plan (the living room); -1: any room.
        static Spot? Choose(SidHomeContext ctx, bool strict, int room)
        {
            var L = ctx.layout;
            var a3 = ctx.ToLocal(ctx.entrance.pos);
            var arrive = new Vector2(a3.x, a3.z);
            float half = BoardW / 2 + 0.06f, y0 = CentreY - BoardH / 2 - 0.05f, y1 = CentreY + BoardH / 2 + 0.05f;
            var fixedDecor = SidHome.FixedDecor(ctx);
            Spot? best = null;
            for (int wi = 0; wi < L.walls.Count; wi++)
            {
                var w = L.walls[wi];
                float len = w.Length;
                if (len < BoardW + 0.3f || w.height < y1 + 0.05f) continue;
                var dir = (w.b - w.a).normalized;
                for (float s = half + 0.12f; s <= len - half - 0.12f; s += 0.1f)
                {
                    float lo = s - half, hi = s + half;
                    bool blocked = false;
                    if (w.openings != null)
                        foreach (var op in w.openings)
                            if (hi > op.from - 0.15f && lo < op.to + 0.15f && y1 > op.bottom && y0 < op.top) { blocked = true; break; }
                    if (blocked) continue;
                    if (fixedDecor != null)
                        foreach (var fd in fixedDecor)
                            if (fd.wall == wi && hi > fd.from && lo < fd.to && y1 > fd.bottom && y0 < fd.top) { blocked = true; break; }
                    if (blocked) continue;
                    // ...or anything else already fixed to the walls (the garden door)
                    foreach (var fd in ctx.extraFixed)
                        if (fd.wall == wi && hi > fd.from - 0.1f && lo < fd.to + 0.1f && y1 > fd.bottom && y0 < fd.top) { blocked = true; break; }
                    if (blocked) continue;
                    var onWall = w.a + dir * s;
                    var front = onWall + w.inward * 0.45f;
                    if (!L.InsideRooms(front, 0.05f)) continue;
                    if (room >= 0 && SidHomeEssentials.RoomAt(L, front) != room) continue;
                    if (strict && ctx.items != null)
                        foreach (var it in ctx.items)
                        {
                            if (it == null || !it.local) continue;
                            var p = new Vector2(it.lx, it.lz);
                            if (it.mount == "wall")
                            {
                                float d = Mathf.Abs(Vector2.Dot(p - w.a, w.inward)), along = Vector2.Dot(p - w.a, dir);
                                if (d < 0.35f && Mathf.Abs(along - s) < half + 0.45f) { blocked = true; break; }
                                continue;
                            }
                            if (it.mount == "rug" || it.mount == "surface") continue;
                            var info = SidCatalog.Get(it.item);
                            float r = info != null ? Mathf.Max(info.box.extents.x, info.box.extents.z) : 0.5f;
                            float top = info != null ? info.box.max.y : 1;
                            if (top < y0 - 0.1f) { if ((p - front).magnitude < r + 0.25f) { blocked = true; break; } continue; }
                            if ((p - front).magnitude < r + 0.55f) { blocked = true; break; }
                        }
                    if (blocked) continue;
                    float dist = Vector2.Distance(front, arrive);
                    float score = dist + (dist < 1.1f ? 2.5f : 0);          // near the door, but not right at it
                    // SH-068: on a wall the home's view looks at.  The view (SidLocationView on the frame) looks along the
                    // frame's -z, so the wall whose inside faces -z is the one it takes away, and a board there was hidden
                    // with it; a wall of another room than the one you come into is out of sight too
                    if (w.inward.y < -0.5f) score += 30;
                    if (SidHomeEssentials.RoomAt(L, front) != SidHomeEssentials.RoomAt(L, arrive)) score += 6;
                    if (best == null || score < best.Value.score)
                        best = new Spot { wall = wi, along = s, point = onWall, inward = w.inward.normalized, dir = dir, score = score };
                }
            }
            return best;
        }

        // ------------------------------------------------------------------ building it
        void Place(SidHomeContext ctx)
        {
            // SH-088: always on a wall of the living room, in every house model (the plan's room of that name); only a plan
            // that names no living room, or whose living room has no wall left at all, falls back to any wall
            int living = SidHomeEssentials.LivingRoom(ctx.layout);
            var spot = Choose(ctx, true, living) ?? Choose(ctx, false, living);
            if (spot == null && living >= 0) { Debug.LogWarning("chores: no free wall in the living room of " + ctx.id + "; the board goes on another wall"); spot = Choose(ctx, true, -1) ?? Choose(ctx, false, -1); }
            if (spot == null) { Debug.LogWarning("chores: no free wall for the chore board in " + ctx.id); return; }
            var s = spot.Value;
            var L = ctx.layout;
            var p = new Placed { ctx = ctx };

            var parent = ctx.furnitureRoot ? ctx.furnitureRoot : ctx.frame;
            var go = new GameObject("Chore board");
            go.transform.SetParent(parent, true);
            var inwardW = ctx.frame.TransformDirection(new Vector3(s.inward.x, 0, s.inward.y)).normalized;
            go.transform.SetPositionAndRotation(ctx.ToWorld(new Vector3(s.point.x, CentreY, s.point.y)) + inwardW * 0.005f, Quaternion.LookRotation(-inwardW, Vector3.up));
            p.go = go;
            // in a house shown room by room it is drawn only with its room (a point just in front of it decides which)
            go.AddComponent<SidRoomFixture>().probe = new Vector3(0, 0, -0.3f);

            var baseMat = Resources.Load<Material>("HouseChores/M_ChoreBoard");
            var shader = Shader.Find("Standard");
            Material Make(Color c, Texture t)
            {
                var m = baseMat ? new Material(baseMat) : new Material(shader ? shader : Shader.Find("Sprites/Default"));
                m.color = c; if (t) m.mainTexture = t;
                if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.08f);
                return m;
            }
            p.frame = Make(SidUI.Hex("#9A6538"), null);
            p.tex = new Texture2D(512, 384, TextureFormat.RGBA32, true) { name = "Chore board notes", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            p.face = Make(Color.white, p.tex);

            // the wooden frame (a slab), the cork face with its notes, and a little ledge underneath
            Part(p, go.transform, PrimitiveType.Cube, "Frame", new Vector3(0, 0, -0.018f), new Vector3(BoardW, BoardH, 0.036f), p.frame);
            Part(p, go.transform, PrimitiveType.Quad, "Cork", new Vector3(0, 0, -0.0375f), new Vector3(BoardW - 0.07f, BoardH - 0.07f, 1), p.face);
            Part(p, go.transform, PrimitiveType.Cube, "Ledge", new Vector3(0, -BoardH / 2 - 0.012f, -0.045f), new Vector3(BoardW * 0.7f, 0.024f, 0.09f), p.frame);
            Paint(p);

            // the prompt
            var pr = new GameObject("Check chore board");
            pr.transform.SetParent(go.transform, false);
            pr.transform.localPosition = new Vector3(0, -0.25f, -0.35f);
            var it = pr.AddComponent<SidInteractable>();
            it.kind = SidKind.Chores; it.id = "home_chores"; it.verb = "Check"; it.radius = 1.7f;
            it.available = () => !SidDecor.Active && !SidMini.Active;
            p.spot = it;
            Label(p);

            // keep the spot: no picture over it, no furniture parked in front of it, and it cuts away with its wall
            float half = BoardW / 2 + 0.04f;
            p.fixedDecor = new SidFixedDecor { wall = s.wall, from = s.along - half, to = s.along + half, bottom = CentreY - BoardH / 2 - 0.04f, top = CentreY + BoardH / 2 + 0.04f };
            ctx.extraFixed.Add(p.fixedDecor);
            var f = s.point + s.inward * 0.3f;
            var c0 = f - s.dir * (BoardW / 2) - s.inward * 0.25f; var c1 = f + s.dir * (BoardW / 2) + s.inward * 0.25f;
            p.keep = Rect.MinMaxRect(Mathf.Min(c0.x, c1.x), Mathf.Min(c0.y, c1.y), Mathf.Max(c0.x, c1.x), Mathf.Max(c0.y, c1.y));
            L.keepClear.Add(p.keep); p.hasKeep = true;
            foreach (var r in p.renderers) { L.wallRenderers.Add(r); L.wallRendererInward.Add(new Vector3(s.inward.x, 0, s.inward.y)); }

            boards[ctx.id] = p;
            Debug.Log("chores: board hung in " + ctx.id + " on wall " + s.wall + " at " + s.along.ToString("0.0") + " m");
        }

        static void Part(Placed p, Transform parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material m)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = name;
            var col = g.GetComponent<Collider>(); if (col) Destroy(col);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos; g.transform.localScale = scale;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            p.renderers.Add(r);
        }

        void Repaint() { foreach (var p in boards.Values) { Paint(p); Label(p); } }

        static void Label(Placed p)
        {
            if (!p.spot) return;
            int total = SidChores.TodayCount, done = SidChores.DoneCount;
            p.spot.label = total == 0 ? "Chore board" : done >= total ? "Chore board (all done!)" : "Chore board (" + done + "/" + total + ")";
        }

        // ------------------------------------------------------------------ the notes on the cork
        static void Paint(Placed p)
        {
            var t = p.tex; if (!t) return;
            int W = t.width, H = t.height;
            var px = new Color32[W * H];
            var rng = new System.Random(11);
            Color cA = SidUI.Hex("#C99A62"), cB = SidUI.Hex("#B5834C"), cD = SidUI.Hex("#94643A");
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var c = Color.Lerp(cA, cB, Mathf.PerlinNoise(x * 0.07f, y * 0.07f));
                    double n = rng.NextDouble();
                    if (n > 0.94) c = Color.Lerp(c, cD, 0.6f); else if (n < 0.04) c = Color.Lerp(c, Color.white, 0.25f);
                    px[y * W + x] = c;
                }
            // texture y runs bottom-up; draw in top-down coordinates
            void Rect(int x0, int y0, int w, int h, Color c)
            {
                for (int y = Mathf.Max(0, y0); y < Mathf.Min(H, y0 + h); y++)
                    for (int x = Mathf.Max(0, x0); x < Mathf.Min(W, x0 + w); x++)
                        px[(H - 1 - y) * W + x] = Color.Lerp(px[(H - 1 - y) * W + x], c, c.a);
            }
            void Line(float x0, float y0, float x1, float y1, float th, Color c)
            {
                int n = Mathf.CeilToInt(Vector2.Distance(new Vector2(x0, y0), new Vector2(x1, y1)) * 2);
                for (int i = 0; i <= n; i++)
                {
                    float k = n == 0 ? 0 : i / (float)n, cx = Mathf.Lerp(x0, x1, k), cy = Mathf.Lerp(y0, y1, k);
                    for (int y = Mathf.FloorToInt(cy - th); y <= Mathf.CeilToInt(cy + th); y++)
                        for (int x = Mathf.FloorToInt(cx - th); x <= Mathf.CeilToInt(cx + th); x++)
                        {
                            if (x < 0 || y < 0 || x >= W || y >= H) continue;
                            float d = Vector2.Distance(new Vector2(x, y), new Vector2(cx, cy));
                            float a = Mathf.Clamp01(th - d + 0.5f) * c.a; if (a <= 0) continue;
                            int idx = (H - 1 - y) * W + x;
                            px[idx] = Color.Lerp(px[idx], c, a);
                        }
                }
            }
            void Pin(float x, float y, Color c) { for (int k = 0; k < 3; k++) Line(x, y, x, y, 7 - k * 2, k == 2 ? Color.white : Color.Lerp(c, Color.black, k == 0 ? 0.35f : 0)); }

            // header strip
            Rect(150, 22, 212, 54, new Color(0, 0, 0, 0.18f));
            Rect(146, 16, 212, 54, SidUI.Hex("#FFFBEF"));
            for (int i = 0; i < 2; i++) Line(170, 34 + i * 18, 330 - i * 50, 34 + i * 18, 2.4f, SidUI.Hex("#7A6A60"));
            Pin(252, 20, SidUI.Hex("#E2655A"));

            var today = SidChores.Today();
            int n2 = today.Count;
            for (int i = 0; i < n2; i++)
            {
                var e = today[i];
                bool done = SidChores.IsDone(e.id);
                int col = i < 3 ? i : i - 3, row = i < 3 ? 0 : 1;
                int perRow = row == 0 ? Mathf.Min(3, n2) : n2 - 3;
                int nw = 118, nh = 128, gap = 26;
                int x0 = W / 2 - (perRow * nw + (perRow - 1) * gap) / 2 + col * (nw + gap);
                int y0 = 96 + row * (nh + 22) + ((i * 7) % 3) * 4;
                Rect(x0 + 5, y0 + 6, nw, nh, new Color(0, 0, 0, 0.2f));
                Rect(x0, y0, nw, nh, done ? SidUI.Hex("#F1EFE4") : SidUI.Hex("#FFFDF5"));
                Rect(x0, y0, nw, 12, e.color);
                for (int l = 0; l < 3; l++) Line(x0 + 16, y0 + 40 + l * 22, x0 + nw - 18 - (l == 2 ? 30 : 0), y0 + 40 + l * 22, 2.2f, new Color(0.48f, 0.42f, 0.38f, done ? 0.35f : 0.85f));
                Pin(x0 + nw / 2f, y0 + 6, e.color);
                if (done) { Line(x0 + 34, y0 + 78, x0 + 54, y0 + 100, 6, SidUI.Hex("#4FB38E")); Line(x0 + 54, y0 + 100, x0 + 92, y0 + 54, 6, SidUI.Hex("#4FB38E")); }
            }
            t.SetPixels32(px);
            t.Apply(true);
        }
    }
}
