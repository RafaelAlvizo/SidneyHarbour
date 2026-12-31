using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>SH-068: every home starts unfurnished except for three things it comes with, a bed, a wardrobe (the
    /// armario) and a TV (SH-088: each in the room it belongs in, in every house model: the bed and the wardrobe in the
    /// Bedroom, the TV in the Living room; <see cref="RoomFor"/>).  They are ordinary furniture: decorating moves them, and a better one from the department store
    /// can take their place, but the last bed and the last TV can't go back in the bag (<see cref="Keeps"/>, SidHome.CanPutAway, the item's
    /// <see cref="SidItem.essential"/> role "bed" / "wardrobe" / "tv").  Everything else (the kitchen, seats, decor) is
    /// bought and placed by the player.
    ///
    /// The TV is <see cref="TvItem"/>, a classic set on a low console built here at run time (the same look as the TV Houses
    /// 1-3 used to have built into their living room wall: that fixed one is retired by <see cref="RetireFixtures"/> and a
    /// movable one stands where it was).</summary>
    public static class SidHomeEssentials
    {
        public const string Bed = "bed", Wardrobe = "wardrobe", Tv = "tv";
        public const string TvItem = "furn_tv_classic", BedItem = "furn_bed_double", WardrobeItem = "furn_dresser";
        /// <summary>The three roles every new home comes with, in the order they are brought in.</summary>
        public static readonly string[] Roles = { Bed, Wardrobe, Tv };
        /// <summary>SH-099: a home always keeps a bed (the night) and a TV; its wardrobe can be put away.</summary>
        public static bool Keeps(string role) => role == Bed || role == Tv;
        /// <summary>Department store pieces that are TVs (their manifest has no "use" for it).</summary>
        static readonly HashSet<string> DeptTvs = new HashSet<string> { "dept_bed_tv_console" };

        public static string Role(string item) => SidCatalog.Get(item)?.essential ?? "";
        public static bool IsTv(string item) => Role(item) == Tv;
        public static string DefaultItem(string role) => role == Bed ? BedItem : role == Wardrobe ? WardrobeItem : role == Tv ? TvItem : null;
        public static string Noun(string role) => role == Bed ? "bed" : role == Wardrobe ? "wardrobe" : role == Tv ? "TV" : "piece";

        /// <summary>The role a department store piece takes in a home (from its "use").</summary>
        internal static string DeptRole(SidDeptItemDef d)
        {
            if (d == null) return "";
            if (DeptTvs.Contains(d.id) || d.use == "tv") return Tv;
            if (d.use == "bed") return Bed;
            if (d.use == "wardrobe") return Wardrobe;
            return "";
        }

        // ------------------------------------------------------------ the classic TV as furniture
        static readonly Color ConsoleC = SidUI.Hex("#7A5034"), Case = SidUI.Hex("#3A2F2B"), Glass = SidUI.Hex("#15161A"), Badge = SidUI.Hex("#F1E2C2");
        const float W = 1.66f, D = 0.5f, TvW = 1.3f, TvH = 0.76f, TvY = 0.72f;
        public static Bounds TvBox => new Bounds(new Vector3(0, (TvY + TvH) / 2, 0), new Vector3(W, TvY + TvH, D));

        /// <summary>SidCatalog.Load: the classic TV (the starter TV of every home; not sold: the store has a bigger one), and the
        /// roles of the department store's beds, wardrobes and TVs.</summary>
        internal static void AddToCatalog(Dictionary<string, SidItem> items)
        {
            items[TvItem] = new SidItem
            {
                id = TvItem, name = "Classic TV & console", category = "Living", price = 0, sell = 0, furniture = true, surface = "floor",
                desc = "A cosy TV on a low walnut console. Every home has one: walk up to it and press E to watch.",
                size = new[] { W, D }, group = "misc", mount = "floor", essential = Tv, box = TvBox, color = ConsoleC, variants = new string[0],
            };
            foreach (var d in SidDeptItems.All) { var role = DeptRole(d); if (role.Length > 0 && items.TryGetValue(d.id, out var it)) it.essential = role; }
        }

        static Transform models;
        static GameObject tvPrefab;
        static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();

        /// <summary>The models built here, the TV's and the doormat's (SidHome.Prefab): each once, kept out of sight.</summary>
        public static GameObject Prefab(string id)
        {
            if (id != TvItem && id != SidDoormat.Item) return null;
            if (id == TvItem && tvPrefab) return tvPrefab;
            if (!models) { var root = new GameObject("Home essential models"); root.SetActive(false); if (Application.isPlaying) Object.DontDestroyOnLoad(root); models = root.transform; }
            if (id == SidDoormat.Item) return SidDoormat.Prefab(models);
            var go = new GameObject(TvItem); go.transform.SetParent(models, false);
            var m = new SidGardenMesh();
            // the console: a low walnut cabinet with two open shelves and four little feet (front +z)
            m.Box(new Vector3(0, 0.29f, 0), new Vector3(1.6f, 0.5f, 0.46f), ConsoleC);
            m.Box(new Vector3(0, 0.555f, 0), new Vector3(W, 0.04f, D), ConsoleC * 1.08f);
            foreach (var dx in new[] { -0.4f, 0.4f }) m.Box(new Vector3(dx, 0.29f, 0.226f), new Vector3(0.7f, 0.36f, 0.012f), ConsoleC * 0.82f);
            foreach (var dx in new[] { -0.74f, 0.74f }) foreach (var dz in new[] { -0.18f, 0.18f }) m.Box(new Vector3(dx, 0.02f, dz), new Vector3(0.05f, 0.04f, 0.05f), ConsoleC * 0.7f);
            // the set on two splayed feet: a dark case, the glass, a cream badge under it
            foreach (var s in new[] { -1f, 1f }) m.Box(new Vector3(s * (TvW / 2 - 0.12f), 0.585f, -0.02f), new Vector3(0.05f, 0.03f, 0.22f), Case, Quaternion.Euler(0, s * 25f, 0));
            m.Box(new Vector3(0, TvY + TvH / 2, -0.02f), new Vector3(TvW, TvH, 0.06f), Case);
            m.Box(new Vector3(0, TvY + TvH / 2 + 0.02f, 0.0155f), new Vector3(TvW - 0.07f, TvH - 0.09f, 0.012f), Glass);
            m.Box(new Vector3(0, TvY + 0.025f, 0.0155f), new Vector3(0.08f, 0.018f, 0.012f), Badge);
            go.AddComponent<MeshFilter>().sharedMesh = m.Build("Classic TV");
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = SidGardenMesh.Toy;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return tvPrefab = go;
        }

        /// <summary>A picture of one of them for the decorate tray, rendered once from its model.</summary>
        public static Texture2D Icon(string id)
        {
            bool mat = id == SidDoormat.Item; if (id != TvItem && !mat) return null;
            if (icons.TryGetValue(id, out var tvIcon) && tvIcon) return tvIcon;
            var prefab = Prefab(id); if (!prefab) return null;
            const int Layer = 31, S = 192;
            var stage = new GameObject("TV icon stage"); stage.transform.position = new Vector3(0, -5200, 0);
            var copy = Object.Instantiate(prefab, stage.transform, false); copy.layer = Layer;
            copy.transform.localRotation = Quaternion.Euler(0, 200, 0);
            var camGo = new GameObject("TV icon camera"); camGo.transform.SetParent(stage.transform, false);
            var cam = camGo.AddComponent<Camera>(); cam.enabled = false; cam.cullingMask = 1 << Layer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.orthographic = true; cam.orthographicSize = mat ? 0.58f : 0.95f;
            camGo.transform.localPosition = mat ? new Vector3(0, 5, 3) : new Vector3(0, 2.2f, 5); camGo.transform.LookAt(stage.transform.position + new Vector3(0, mat ? 0 : 0.72f, 0));
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 30;
            var lightGo = new GameObject("TV icon light"); lightGo.transform.SetParent(stage.transform, false); lightGo.transform.rotation = Quaternion.Euler(40, 160, 0);
            var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.cullingMask = 1 << Layer; light.intensity = 1.15f;
            var rt = RenderTexture.GetTemporary(S, S, 16, RenderTextureFormat.ARGB32);
            var active = RenderTexture.active;
            try
            {
                cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt;
                icons[id] = tvIcon = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = id };
                tvIcon.ReadPixels(new Rect(0, 0, S, S), 0, 0); tvIcon.Apply();
            }
            finally
            {
                RenderTexture.active = active; cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
                stage.SetActive(false); Object.Destroy(stage);
            }
            return tvIcon;
        }

        // ------------------------------------------------------------ the TV built into Houses 1-3
        public struct Spot { public Vector3 pos; public float yaw; }
        static readonly Dictionary<Transform, Spot?> fixtureSpots = new Dictionary<Transform, Spot?>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { fixtureSpots.Clear(); tvPrefab = null; icons.Clear(); models = null; }

        /// <summary>Take the TV that Houses 1-3 had built into their living room out of an interior plan (its mesh, its
        /// collider and the keep-clear strip in front of it), and remember where it stood: a home's own movable TV goes there.
        /// Safe to call again; null when the plan never had one (the kit cottages).</summary>
        public static Spot? RetireFixtures(Transform frame)
        {
            if (!frame) return null;
            var key = frame;
            if (fixtureSpots.TryGetValue(key, out var known)) return known;
            Bounds b = default; bool any = false;
            var toLocal = frame.worldToLocalMatrix;
            void Grow(Vector3 local) { if (!any) { b = new Bounds(local, Vector3.zero); any = true; } else b.Encapsulate(local); }
            foreach (var t in frame.GetComponentsInChildren<Transform>(true))
            {
                if (t == frame || !t.name.StartsWith("Fixtures") || (t.parent && t.parent.name.StartsWith("Fixtures"))) continue;
                foreach (var mf in t.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (!mf.sharedMesh) continue;
                    var m = toLocal * mf.transform.localToWorldMatrix; var mb = mf.sharedMesh.bounds;
                    for (int k = 0; k < 8; k++)
                        Grow(m.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1))));
                }
                t.gameObject.SetActive(false);
            }
            foreach (var c in frame.GetComponentsInChildren<BoxCollider>(true))
            {
                if (c.name != "TV console") continue;
                if (!any) { var m = toLocal * c.transform.localToWorldMatrix; Grow(m.MultiplyPoint3x4(c.center - c.size / 2)); Grow(m.MultiplyPoint3x4(c.center + c.size / 2)); }
                c.enabled = false;
            }
            Spot? spot = null;
            if (any)
            {
                var layout = frame.GetComponent<SidInteriorLayout>();
                var r = Rect.MinMaxRect(b.min.x, b.min.z, b.max.x, b.max.z);
                if (layout)
                {
                    // the strip that kept the fixture's place clear (the TV can move now, so nothing need stay clear there)
                    var grown = Rect.MinMaxRect(r.xMin - 0.3f, r.yMin - 0.3f, r.xMax + 0.3f, r.yMax + 0.3f);
                    layout.keepClear.RemoveAll(k => grown.Contains(k.min) && grown.Contains(k.max));
                }
                // it faces into the room: along its thin side, towards the room
                var c = new Vector2(r.center.x, r.center.y);
                bool thinX = r.width < r.height;
                Vector2 axis = thinX ? Vector2.right : Vector2.up;
                Vector2 face = layout && !layout.InsideRooms(c + axis * 0.7f, 0.05f) ? -axis : axis;
                spot = new Spot { pos = new Vector3(c.x, 0, c.y), yaw = Mathf.Atan2(face.x, face.y) * Mathf.Rad2Deg };
            }
            fixtureSpots[key] = spot;
            return spot;
        }

        // ------------------------------------------------------------ SH-088: each essential has its room
        /// <summary>The room a role belongs in, as a word of the room's name: the bed and the wardrobe in the Bedroom, the TV in
        /// the Living room (the chore board hangs in the Living room too: SidChoreBoardSpot).  Null: no room of its own.</summary>
        public static string RoomWord(string role) => role == Tv ? "living" : role == Bed || role == Wardrobe ? "bed" : null;
        /// <summary>The room of this plan a role belongs in (by the plan's own room names, so it holds in every house model
        /// whatever its layout), or -1 when the plan names no such room.</summary>
        public static int RoomFor(SidInteriorLayout L, string role) => RoomNamed(L, RoomWord(role));
        /// <summary>The plan's living room (-1: it names none).</summary>
        public static int LivingRoom(SidInteriorLayout L) => RoomNamed(L, "living");
        static int RoomNamed(SidInteriorLayout L, string word)
        {
            if (!L || string.IsNullOrEmpty(word) || L.rooms == null || L.roomNames == null) return -1;
            for (int i = 0; i < L.rooms.Count && i < L.roomNames.Count; i++)
                if (!string.IsNullOrEmpty(L.roomNames[i]) && L.roomNames[i].IndexOf(word, System.StringComparison.OrdinalIgnoreCase) >= 0) return i;
            return -1;
        }
        static bool Within(Rect r, Vector2 p, float slack) => p.x >= r.xMin - slack && p.x <= r.xMax + slack && p.y >= r.yMin - slack && p.y <= r.yMax + slack;
        /// <summary>A saved piece stands in this room (by its middle).  True when the plan has no such room.</summary>
        public static bool CentreInRoom(SidInteriorLayout L, int room, SidPlaced p)
            => !L || room < 0 || room >= L.rooms.Count || (p != null && Within(L.rooms[room], new Vector2(p.lx, p.lz), 0));
        /// <summary>The corners of a piece's footprint on the floor at this pose (frame x/z).</summary>
        static Vector2[] Footprint(Bounds box, Spot at)
        {
            var q = Quaternion.Euler(0, at.yaw, 0); var c = new Vector2[4];
            for (int k = 0; k < 4; k++)
            {
                var l = at.pos + q * new Vector3((k & 1) == 0 ? box.min.x : box.max.x, 0, (k & 2) == 0 ? box.min.z : box.max.z);
                c[k] = new Vector2(l.x, l.z);
            }
            return c;
        }
        /// <summary>The whole piece stands inside this room at this pose.  True when the plan has no such room.</summary>
        public static bool InRoom(SidInteriorLayout L, int room, Bounds box, Spot at, float slack = 0.06f)
        {
            if (!L || room < 0 || room >= L.rooms.Count) return true;
            foreach (var c in Footprint(box, at)) if (!Within(L.rooms[room], c, slack)) return false;
            return true;
        }

        /// <summary>Where an essential goes in the room it belongs in (<paramref name="room"/>; -1: anywhere): the place this
        /// kind of house keeps for it (<paramref name="prefer"/>: the starter list, the spot of the retired built-in TV) when
        /// that is in the room and free; else a free stretch of that room's walls; else any free floor of the room.  Null
        /// when the room has no place left.</summary>
        public static Spot? RoomSpot(SidInteriorLayout L, int room, string item, List<SidPlaced> items, Spot? prefer, Vector2 arrive)
        {
            var box = SidHome.ModelBounds(item);
            if (prefer.HasValue && (!L || InRoom(L, room, box, prefer.Value)) && Clear(item, prefer.Value, items)) return prefer;
            if (!L) return null;
            var wall = WallSpot(L, arrive, box, items, room, room >= 0);
            return wall ?? FloorSpot(L, room, item, box, items);
        }

        /// <summary>Any free floor of a room for a piece (nearest the room's middle): inside the room, off the keep-clear areas
        /// and clear of what stands there.</summary>
        static Spot? FloorSpot(SidInteriorLayout L, int room, string item, Bounds box, List<SidPlaced> items)
        {
            if (room < 0 || room >= L.rooms.Count) return null;
            var r = L.rooms[room]; Spot? best = null; float bestD = float.MaxValue;
            for (float x = r.xMin + 0.2f; x <= r.xMax - 0.2f; x += 0.2f)
                for (float z = r.yMin + 0.2f; z <= r.yMax - 0.2f; z += 0.2f)
                    for (int y = 0; y < 4; y++)
                    {
                        var at = new Spot { pos = new Vector3(x, 0, z), yaw = y * 90 };
                        float d = (new Vector2(x, z) - r.center).sqrMagnitude + y * 0.001f;
                        if (d >= bestD || !InRoom(L, room, box, at, -0.03f)) continue;
                        var f = Footprint(box, at);
                        var foot = Rect.MinMaxRect(f.Min(p => p.x), f.Min(p => p.y), f.Max(p => p.x), f.Max(p => p.y));
                        if (L.InKeepClear(foot) || !Clear(item, at, items)) continue;
                        best = at; bestD = d;
                    }
            return best;
        }

        // ------------------------------------------------------------ finding a place against a wall
        /// <summary>A place for a floor piece against a wall, facing into the room: clear of door and window openings up to its
        /// height, of keep-clear areas and of what already stands in the home.  The room you come into first, and a wall the
        /// view from the door looks at (the back and side walls, not the front wall the doll's-house view takes away).
        /// Null when no wall has room.  <paramref name="onlyRoom"/> (SH-088): only walls of <paramref name="preferRoom"/>, with
        /// the whole piece inside that room.</summary>
        public static Spot? WallSpot(SidInteriorLayout L, Vector2 arrive, Bounds box, List<SidPlaced> items, int preferRoom = -1, bool onlyRoom = false)
        {
            if (!L) return null;
            float width = box.size.x, depth = box.size.z, height = box.max.y;
            int entranceRoom = preferRoom >= 0 ? preferRoom : RoomAt(L, arrive);
            Spot? best = null; float bestScore = float.MaxValue;
            for (int wi = 0; wi < L.walls.Count; wi++)
            {
                var w = L.walls[wi]; float len = w.Length;
                if (len < width + 0.2f) continue;
                var dir = (w.b - w.a) / len; var inward = w.inward.normalized;
                for (float s = width / 2 + 0.1f; s <= len - width / 2 - 0.1f; s += 0.1f)
                {
                    float lo = s - width / 2 - 0.05f, hi = s + width / 2 + 0.05f;
                    bool blocked = false;
                    if (w.openings != null)
                        foreach (var op in w.openings) if (hi > op.from && lo < op.to && op.bottom < height + 0.05f) { blocked = true; break; }
                    if (blocked) continue;
                    var c = w.a + dir * s + inward * (-box.min.z + 0.03f);
                    var corners = new[] { c - dir * width / 2 + inward * (box.min.z - 0.02f), c + dir * width / 2 + inward * (box.min.z - 0.02f), c - dir * width / 2 + inward * box.max.z, c + dir * width / 2 + inward * box.max.z };
                    if (corners.Any(p => !L.InsideRooms(p, -0.04f))) continue;
                    if (onlyRoom && entranceRoom >= 0 && entranceRoom < L.rooms.Count && corners.Any(p => !Within(L.rooms[entranceRoom], p, 0.06f))) continue;
                    var foot = Rect.MinMaxRect(corners.Min(p => p.x), corners.Min(p => p.y), corners.Max(p => p.x), corners.Max(p => p.y));
                    if (L.InKeepClear(foot)) continue;
                    // a way in: a body's width free in front of it
                    if (!L.InsideRooms(c + inward * (box.max.z + 0.6f), 0.05f)) continue;
                    if (items != null)
                        foreach (var it in items)
                        {
                            if (it == null || !it.local || it.mount == "wall" || it.mount == "rug" || it.mount == "surface") continue;
                            var info = SidCatalog.Get(it.item);
                            float rr = info != null ? Mathf.Max(info.box.extents.x, info.box.extents.z) : 0.5f;
                            if (Vector2.Distance(new Vector2(it.lx, it.lz), c) < rr + Mathf.Max(width, depth) / 2 + 0.1f) { blocked = true; break; }
                        }
                    if (blocked) continue;
                    float score = (RoomAt(L, c) == entranceRoom ? 0 : 8) + (inward.y > 0.5f ? 30 : inward.y < -0.5f ? 0 : 1.5f)
                        + (onlyRoom && entranceRoom >= 0 && entranceRoom < L.rooms.Count ? Mathf.Abs(Vector2.Dot(c - L.rooms[entranceRoom].center, dir)) : Mathf.Abs(s - len / 2)) * 0.15f;
                    if (score < bestScore) { bestScore = score; best = new Spot { pos = new Vector3(c.x, 0, c.y), yaw = Mathf.Atan2(inward.x, inward.y) * Mathf.Rad2Deg }; }
                }
            }
            return best;
        }

        public static int RoomAt(SidInteriorLayout L, Vector2 p)
        {
            for (int i = 0; i < L.rooms.Count; i++) if (L.rooms[i].Contains(p)) return i;
            return -1;
        }

        /// <summary>Does a piece at this pose stand clear of the others (centre distance against their sizes)?</summary>
        public static bool Clear(string item, Spot at, List<SidPlaced> items)
        {
            var me = SidCatalog.Get(item); float r = me != null ? Mathf.Max(me.box.extents.x, me.box.extents.z) : 0.5f;
            foreach (var it in items)
            {
                if (it == null || !it.local || it.mount == "wall" || it.mount == "rug" || it.mount == "surface") continue;
                var info = SidCatalog.Get(it.item);
                float rr = info != null ? Mathf.Max(info.box.extents.x, info.box.extents.z) : 0.5f;
                if (Vector2.Distance(new Vector2(it.lx, it.lz), new Vector2(at.pos.x, at.pos.z)) < (r + rr) * 0.8f) return false;
            }
            return true;
        }
    }
}
