using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The player's furniture in every home (Update 2.0).  Each registered SidHomeContext (the starter
    /// cottage, built here from Resources/sidney_cottage.json, or a plot house from SidHousing) gets its pieces
    /// spawned from its save list in interior-frame coordinates, deduped by uid.  Also: functional furniture
    /// (bed, sewing table, seats, kitchen), essentials that can never be lost, paint, the cozy rating (only what
    /// you add beyond the starter set counts), waking up beside the bed you used, live quest targets, and the
    /// way into decorating (SidDecor).</summary>
    public class SidHome : MonoBehaviour
    {
        public static SidHome I;
        public GameObject[] prefabs;         // named furn_* (filled by the scene builder)
        public GameObject plantPrefab, easelPrefab;
        public string[] seatIds; public float[] seatTops;    // measured seat heights of the sittable furniture (scene builder)
        static float SeatTop(string item, float fallback)
        {
            if (I && I.seatIds != null) for (int i = 0; i < I.seatIds.Length && i < I.seatTops.Length; i++) if (I.seatIds[i] == item) return I.seatTops[i];
            return fallback;
        }

        readonly Dictionary<string, SidFurniture> live = new Dictionary<string, SidFurniture>();     // every spawned piece, by uid
        readonly Dictionary<string, GameObject> byId = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, SidFurniture> none = new Dictionary<string, SidFurniture>();
        static readonly Dictionary<string, Bounds> modelBounds = new Dictionary<string, Bounds>();
        static readonly Collider[] probe = new Collider[16];
        static readonly int StaticFoliageId = Shader.PropertyToID("_SidneyStaticFoliage");
        static MaterialPropertyBlock furnitureBlock;
        // A rug authored exactly on y=0 can fight the floor's depth (and its shadow) as the camera moves.
        // Three millimetres is below a visible placement step but comfortably separates the two surfaces.
        public const float RugRenderClearance = 0.003f;
        /// <summary>Every piece in every registered home (allocation-free to iterate).</summary>
        public static Dictionary<string, SidFurniture>.ValueCollection Pieces => (I ? I.live : none).Values;
        public static int PieceCount => I ? I.live.Count : 0;

        void Awake()
        {
            I = this; SidGarden.plantPrefab = plantPrefab;
            if (prefabs != null) foreach (var p in prefabs) if (p) byId[p.name] = p;
            SidHomes.Registered += OnRegistered;
            SidHomes.Changed += OnHomesChanged;
            SidSave.OnMigrate += Migrate;
            SidGame.BedSpawn = WakeSpot;
            SidGame.Handlers[SidKind.Decorate] = t => Enter();        // any "Decorate" interactable a home puts up
            SidGame.Handlers[SidKind.Tv] = t => SidTv.Open(t);        // a home's TV (SH-068)
            SidGame.Handlers[SidKind.Tea] = t => SidTea.Open();       // the kettle on a home's stove (SH-068)
            if (!GetComponent<SidDecor>()) gameObject.AddComponent<SidDecor>();
            if (!GetComponent<SidChoreBoardSpot>()) gameObject.AddComponent<SidChoreBoardSpot>();   // after the furniture listeners
        }
        void OnDestroy()
        {
            if (I != this) return;
            SidHomes.Registered -= OnRegistered; SidHomes.Changed -= OnHomesChanged; SidSave.OnMigrate -= Migrate;
            if (SidGame.BedSpawn == (System.Func<SidSpawn?>)WakeSpot) SidGame.BedSpawn = null;
            SidGame.Handlers.Remove(SidKind.Decorate);
            SidGame.Handlers.Remove(SidKind.Tv);
            SidGame.Handlers.Remove(SidKind.Tea);
            I = null;
        }

        public GameObject Prefab(string id)
        {
            if (id != null && byId.TryGetValue(id, out var p)) return p;
            var dept = SidDeptItems.Prefab(id);                     // department store items live in Resources
            if (dept) return dept;
            var essential = SidHomeEssentials.Prefab(id);           // the classic TV every home has is built at run time
            return essential ? essential : SidHomeGarden.PlanterPrefab(id);   // a garden's planters are built at run time
        }

        // ------------------------------------------------------------ homes and their furniture
        /// <summary>Begin (new game or continue): forget every piece from before and (re)register the cottage, if the
        /// town still has one.  Plot houses re-register themselves in SidGame.OnBegin, which spawns their furniture.</summary>
        public static void LoadFurniture()
        {
            if (!I) return;
            if (SidDecor.Active) SidDecor.I.End(true);
            var s = SidSave.State;
            foreach (var f in I.live.Values) if (f) Destroy(f.gameObject);
            I.live.Clear();
            if (!SidWorld.I || !SidWorld.I.HasCottage) return;           // your only home is the house you build
            var ctx = SidDecorCottage.Context(I.transform);
            if (ctx == null) { Debug.LogError("decor: the cottage context could not be built; no furniture spawned"); return; }
            ctx.items = s.home;
            if (s.home.Count == 0 && !s.Flag("home_seeded"))
            {
                s.SetFlag("home_seeded");
                foreach (var st in SidDecorCottage.Starters) s.home.Add(NewPlaced(ctx, st.item, st.pos, st.yaw, st.mount));
            }
            SidHomes.Register(ctx);
        }

        /// <summary>The cottage's context (null before the first Begin).</summary>
        public static SidHomeContext Cottage => SidHomes.Get("cottage");

        void OnRegistered(SidHomeContext ctx)
        {
            if (ctx == null || ctx.items == null) return;
            if (SidDecor.Active && SidDecor.Ctx != null && SidDecor.Ctx.id == ctx.id) SidDecor.I.End(true);
            // a re-registration (house moved, game restarted) replaces whatever was spawned for this home
            Prune(f => f.home == null || f.home.id == ctx.id);
            var seen = new HashSet<string>();
            int refunded = 0;
            for (int i = 0; i < ctx.items.Count; i++)
            {
                var p = ctx.items[i];
                if (p == null || string.IsNullOrEmpty(p.item)) { ctx.items.RemoveAt(i--); continue; }
                if (string.IsNullOrEmpty(p.uid)) p.uid = System.Guid.NewGuid().ToString("N");
                if (!seen.Add(p.uid)) { ctx.items.RemoveAt(i--); continue; }   // never twice
                if (live.TryGetValue(p.uid, out var other))
                {
                    // the same piece in another home's list (a house that moved with its furniture): the newest home keeps it
                    if (other && other.home != null && other.home != ctx && other.home.items != null && other.home.items != ctx.items) other.home.items.Remove(other.placed);
                    Despawn(other); live.Remove(p.uid);
                }
                if (!p.local) ToLocal(ctx, p);
                if (string.IsNullOrEmpty(p.mount)) p.mount = DefaultMount(p.item, p.ly);
                // a piece that ended up outside the rooms (old saves only tested its centre): back to the bag
                var it = SidCatalog.Get(p.item);
                if ((p.mount == "floor" || p.mount == "rug") && ctx.layout && !ctx.layout.InsideRooms(new Vector2(p.lx, p.lz), -0.25f) && (it == null || string.IsNullOrEmpty(it.essential)))
                {
                    SidSave.State.Add(p.item, 1); ctx.items.RemoveAt(i--); refunded++; continue;
                }
                Spawn(ctx, p);
            }
            Physics.SyncTransforms();
            if (ctx.id == "cottage") EnsureEssentials(ctx);
            ApplyPaint(ctx);
            if (!ctx.garden) Baseline(ctx);
            SidDecorReach.Invalidate();
            if (refunded > 0) SidHUD.I?.Toast(refunded == 1 ? "A piece of furniture that had wandered outside is back in your bag." : refunded + " pieces of furniture that had wandered outside are back in your bag.", SidUI.Sea, 5);
        }

        void OnHomesChanged()
        {
            // a home went away (sold, moved, a new game): its pieces go with it
            if (SidDecor.Active && !SidHomes.All.Contains(SidDecor.Ctx)) SidDecor.I.End(true);
            Prune(f => f.home == null || !SidHomes.All.Contains(f.home));
        }

        static readonly List<string> dropKeys = new List<string>();
        /// <summary>Forget pieces by key: those matching <paramref name="drop"/> and those whose objects are already gone
        /// (a house destroyed with its furniture root), so the registry never keeps dead entries.</summary>
        void Prune(System.Func<SidFurniture, bool> drop)
        {
            dropKeys.Clear();
            foreach (var kv in live) if (!kv.Value || drop(kv.Value)) dropKeys.Add(kv.Key);
            foreach (var k in dropKeys) { var f = live[k]; live.Remove(k); if (f) { f.gameObject.SetActive(false); Destroy(f.gameObject); } }
            if (dropKeys.Count > 0) SidDecorReach.Invalidate();
        }

        static string DefaultMount(string item, float ly)
        {
            var it = SidCatalog.Get(item);
            if (it != null && (it.mount == "rug" || it.mount == "wall")) return it.mount;
            return ly > 0.1f && it != null && it.OnSurface ? "surface" : "floor";
        }
        static void ToLocal(SidHomeContext ctx, SidPlaced p)
        {
            var l = ctx.ToLocal(p.Pos);
            p.lx = l.x; p.ly = Mathf.Abs(l.y) < 0.03f ? 0 : l.y; p.lz = l.z; p.lyaw = ctx.YawToLocal(p.yaw); p.local = true;
        }
        /// <summary>Keep the legacy world pose in step with the frame pose (old readers, map markers).</summary>
        static void SyncWorld(SidHomeContext ctx, SidPlaced p)
        {
            var w = ctx.ToWorld(p.LocalPos); p.x = w.x; p.y = w.y; p.z = w.z; p.yaw = Mathf.Repeat(ctx.YawToWorld(p.lyaw), 360);
        }
        public static SidPlaced NewPlaced(SidHomeContext ctx, string item, Vector3 local, float yaw, string mount)
        {
            var p = new SidPlaced { uid = System.Guid.NewGuid().ToString("N"), item = item, local = true, lx = local.x, ly = local.y, lz = local.z, lyaw = yaw, mount = mount ?? "floor" };
            if (ctx != null && ctx.frame) SyncWorld(ctx, p);
            return p;
        }

        /// <summary>The model's bounds in its own space: measured from the prefab's meshes (exact, whatever the
        /// yaw) with the catalogue's measured box as the fallback.</summary>
        public static Bounds ModelBounds(string id)
        {
            if (id != null && modelBounds.TryGetValue(id, out var b)) return b;
            var prefab = I ? I.Prefab(id) : null; bool any = false; b = new Bounds();
            if (prefab)
            {
                var root = prefab.transform.worldToLocalMatrix;
                foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = mf.sharedMesh; if (!mesh) continue;
                    var m = root * mf.transform.localToWorldMatrix; var mb = mesh.bounds;
                    for (int k = 0; k < 8; k++)
                    {
                        var c = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                        var p = m.MultiplyPoint3x4(c);
                        if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                    }
                }
            }
            if (!any) { var it = SidCatalog.Get(id); b = it != null ? it.box : new Bounds(new Vector3(0, 0.4f, 0), new Vector3(0.8f, 0.8f, 0.8f)); }
            if (id != null) modelBounds[id] = b;
            return b;
        }

        /// <summary>Instantiate one saved piece at its frame pose under the home's furniture root.</summary>
        public SidFurniture Spawn(SidHomeContext ctx, SidPlaced pl)
        {
            var prefab = Prefab(pl.item);
            if (!prefab) { Debug.LogWarning("decor: no model for " + pl.item + " (kept in the save)"); return null; }
            var parent = ctx.furnitureRoot ? ctx.furnitureRoot : ctx.frame;
            string mount = string.IsNullOrEmpty(pl.mount) ? "floor" : pl.mount;
            var renderPos = pl.LocalPos + Vector3.up * (mount == "rug" ? RugRenderClearance : 0);
            var go = Instantiate(prefab, ctx.ToWorld(renderPos), Quaternion.Euler(0, ctx.YawToWorld(pl.lyaw), 0), parent);
            go.name = pl.item;
            var f = go.AddComponent<SidFurniture>();
            f.uid = ctx.guest ? ctx.sharedId + ":" + pl.uid : pl.uid; f.item = pl.item; f.home = ctx; f.placed = pl;
            f.lpos = pl.LocalPos; f.lyaw = pl.lyaw; f.mount = mount;
            f.bounds = ModelBounds(pl.item); f.baseScale = go.transform.localScale;
            ConfigureRenderers(f);
            // the collider is the model's own box, rotated with it (an axis-aligned world box was skewed at 45°)
            f.box = go.AddComponent<BoxCollider>();
            f.box.center = f.bounds.center; f.box.size = Vector3.Max(f.bounds.size, new Vector3(0.02f, 0.02f, 0.02f));
            f.box.isTrigger = f.mount == "rug" || f.mount == "wall";
            Functional(f);
            SyncWorld(ctx, pl);
            live[f.uid] = f;
            return f;
        }

        /// <summary>A piece made for the hand (from the tray): spawned but not yet in the save or out of the bag.</summary>
        public static SidFurniture SpawnLoose(SidHomeContext ctx, string item, Vector3 local, float yaw, string mount)
        {
            if (!I) return null;
            var pl = NewPlaced(ctx, item, local, yaw, mount);
            return I.Spawn(ctx, pl);
        }
        /// <summary>The piece in hand was placed: into the save, out of the bag.  SH-088: the two always go together (a piece is
        /// in the home or in the bag, never both and never neither): with none left in the bag nothing is set out (false, and
        /// the loose piece is taken away), and a piece that is already this home's is not counted twice.</summary>
        public static bool Adopt(SidFurniture f)
        {
            if (!f || f.home == null || f.placed == null) return false;
            if (!f.home.items.Contains(f.placed))
            {
                if (SidSave.State.Count(f.item) < 1) { Debug.LogWarning("decor: no " + f.item + " left in the bag; nothing set out"); Despawn(f); return false; }
                f.home.items.Add(f.placed);
                SidSave.State.Add(f.item, -1); SidHouseSecurity.BagChange(f.home, f.item, -1);
            }
            SidDecorReach.Invalidate();
            return true;
        }
        /// <summary>Commit a pose (frame space): the save entry, the legacy world pose and the transform.</summary>
        public static void SetPose(SidFurniture f, SidPose p)
        {
            if (!f) return;
            f.lpos = p.pos; f.lyaw = Mathf.Repeat(p.yaw + 180, 360) - 180; f.mount = p.mount;
            var pl = f.placed;
            if (pl != null) { pl.local = true; pl.lx = p.pos.x; pl.ly = p.pos.y; pl.lz = p.pos.z; pl.lyaw = f.lyaw; pl.mount = p.mount; SyncWorld(f.home, pl); }
            var renderPos = p.pos + Vector3.up * (p.mount == "rug" ? RugRenderClearance : 0);
            f.transform.SetPositionAndRotation(f.home.ToWorld(renderPos), Quaternion.Euler(0, f.home.YawToWorld(f.lyaw), 0));
            f.transform.localScale = f.baseScale;       // recover cleanly from any interrupted legacy placement effect
            ConfigureRenderers(f);                      // lifting temporarily replaces and clears per-slot properties
            if (f.box) f.box.isTrigger = p.mount == "rug" || p.mount == "wall";
            SidDecorReach.Invalidate();
        }

        /// <summary>Furniture-only rendering policy. It preserves authored materials: rugs merely stop casting an
        /// unstable coplanar shadow, and indoor plant cards keep the foliage shader but opt out of outdoor wind.</summary>
        static void ConfigureRenderers(SidFurniture f)
        {
            bool plant = f.item == "furn_plant_tall" || f.item == "furn_plant_small";
            bool repairedFurniture = plant || f.item == "furn_floor_lamp" || f.item == "furn_table_lamp" ||
                f.item == "furn_birdbath" || f.item == "furn_side_table";
            if (repairedFurniture) SidStableFurnitureMesh.Apply(f.gameObject);
            SidDye.Apply(f);
            foreach (var r in f.GetComponentsInChildren<Renderer>(true))
            {
                if (f.mount == "rug") r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (!plant) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (!m || !m.shader || m.shader.name != "Sidney/Foliage") continue;
                    if (furnitureBlock == null) furnitureBlock = new MaterialPropertyBlock();
                    furnitureBlock.Clear(); r.GetPropertyBlock(furnitureBlock, i);
                    furnitureBlock.SetFloat(StaticFoliageId, 1);
                    r.SetPropertyBlock(furnitureBlock, i);
                }
            }
        }
        public static void Despawn(SidFurniture f)
        {
            if (!f) return;
            if (I && I.live.TryGetValue(f.uid ?? "", out var x) && x == f) I.live.Remove(f.uid);
            f.gameObject.SetActive(false); Destroy(f.gameObject);
            SidDecorReach.Invalidate();
        }

        internal static void ClearShared(SidHomeContext ctx)
        {
            if (!I || ctx == null) return;
            foreach (var f in Pieces.Where(f => f && f.home == ctx).ToArray()) Despawn(f);
        }

        /// <summary>Apply an approved snapshot in place. Other homes, bags and local-save migrations are untouched.</summary>
        internal static void SyncShared(SidHomeContext ctx, SidHouse source)
        {
            if (!I || ctx == null || source?.items == null) return;
            SyncItems(ctx, source.items);
            ctx.setWallTint?.Invoke(source.wallTint); ctx.setFloorTint?.Invoke(source.floorTint); ctx.setPaints?.Invoke(SidHomePaint.Copy(source.paints));
            ApplyPaint(ctx); Physics.SyncTransforms();
        }
        /// <summary>Make a home's pieces match a list (copied first, so the list may be the home's own): a house's
        /// furniture, or a garden's ornaments.</summary>
        internal static void SyncItems(SidHomeContext ctx, List<SidPlaced> source)
        {
            if (!I || ctx == null || ctx.items == null || source == null) return;
            var items = source.Select(p => JsonUtility.FromJson<SidPlaced>(JsonUtility.ToJson(p))).ToList();
            var existing = Pieces.Where(f => f && f.home == ctx).ToArray();
            foreach (var f in existing) if (!items.Exists(p => p.uid == f.placed.uid && p.item == f.item)) Despawn(f);
            ctx.items.Clear(); ctx.items.AddRange(items);
            foreach (var p in items)
            {
                var f = existing.FirstOrDefault(x => x && x.placed.uid == p.uid && x.item == p.item);
                if (!f) I.Spawn(ctx, p);
                else { f.placed = p; SetPose(f, new SidPose { pos = p.LocalPos, yaw = p.lyaw, mount = p.mount, wall = -1 }); }
            }
            Physics.SyncTransforms();
        }

        static string Role(SidFurniture f) { var it = f ? f.Item : null; return it != null ? it.essential : ""; }
        /// <summary>Could this piece go back in the bag?  Never the last bed or TV of a home (SH-068; to change one, place
        /// the new one first, then put the old one away).  SH-099: the wardrobe may go; clothes are in the phone too.</summary>
        public static bool CanPutAway(SidFurniture f, out string why)
        {
            why = null; var role = Role(f);
            if (!SidHomeEssentials.Keeps(role)) return true;
            foreach (var o in Pieces) if (o && o != f && o.home == f.home && Role(o) == role) return true;
            string noun = SidHomeEssentials.Noun(role);
            why = "Every home keeps a " + noun + ": place another " + noun + " first, then put this one away";
            return false;
        }
        /// <summary>Back in the bag (always refunded), and out of the save.</summary>
        public static void PutAway(SidFurniture f)
        {
            if (!f) return;
            if (f.home != null && f.placed != null && f.home.items.Remove(f.placed))
            { SidSave.State.Add(f.item, 1); SidHouseSecurity.BagChange(f.home, f.item, 1); SidDye.Stash(f.item, f.placed.variant); }
            Despawn(f);
        }

        // ------------------------------------------------------------ what furniture does
        static void Functional(SidFurniture f)
        {
            var go = f.gameObject; string item = f.item;
            var spots = new List<Vector3>(); var names = new List<string>();
            void Add(SidKind k, string label, string verb, Vector3 local, float radius = 1.6f)
            {
                var c = new GameObject(label); c.transform.SetParent(go.transform, false); c.transform.localPosition = local;
                var it = c.AddComponent<SidInteractable>(); it.kind = k; it.id = "home_" + item; it.label = label; it.verb = verb; it.radius = radius;
                spots.Add(local); names.Add("the " + SidDecorPlacement.Lower(label));
            }
            void Seat(Vector3 local, float h)
            {
                var c = new GameObject("Seat"); c.transform.SetParent(go.transform, false); c.transform.localPosition = local + new Vector3(0, 0, 0.35f);
                var it = c.AddComponent<SidInteractable>(); it.kind = SidKind.Seat; it.id = "home_seat"; it.label = "Seat"; it.verb = "Sit"; it.radius = 1.3f;
                var sp = new GameObject("SeatPoint").transform; sp.SetParent(go.transform, false); sp.localPosition = local + new Vector3(0, 0, 0.05f); sp.localRotation = Quaternion.identity;
                it.seat = sp; it.seatTop = SeatTop(item, h);
                SidSeats.Fit(it);
            }
            // a bed: sleep on one side of its foot, sit on the edge on the other (SH-068: an unfurnished home still has
            // somewhere to sit down)
            void BedWithSeat()
            {
                var b = ModelBounds(item);
                float side = Mathf.Min(0.45f, b.extents.x * 0.45f), foot = b.max.z;
                Add(SidKind.Bed, "Bed", "Sleep", new Vector3(side, 0.5f, Mathf.Min(0.6f, foot)), 1.8f);
                Seat(new Vector3(b.center.x - side, 0, foot - 0.32f), 0.52f);
            }
            switch (item)
            {
                case "furn_bed_double": case "furn_bed_single": BedWithSeat(); break;
                case SidHomeEssentials.TvItem: Add(SidKind.Tv, "TV", "Watch TV", new Vector3(0, 0.9f, 0.85f), 1.7f); break;
                case "furn_sewing_table": Add(SidKind.Sewing, "Sewing table", "Sew", new Vector3(0, 0.8f, 0.5f), 1.6f); break;
                case "furn_kitchen_counter": Add(SidKind.Sink, "Sink", "Wash dishes", new Vector3(-0.5f, 0.9f, 0.6f), 1.5f); break;
                // the stove: Cook (a picnic) on one side, the kettle (Make tea) on the other (SH-068)
                case "furn_stove": Add(SidKind.Kitchen, "Stove", "Cook", new Vector3(-0.28f, 0.9f, 0.7f), 1.5f); Add(SidKind.Tea, "Kettle", "Make tea", new Vector3(0.3f, 0.9f, 0.7f), 1.5f); break;
                case "furn_dresser": Add(SidKind.Wardrobe, "Dresser", "Change clothes", new Vector3(0, 0.8f, 0.6f), 1.5f); break;
                case "furn_sofa": case "furn_sofa_navy": Seat(new Vector3(-0.45f, 0, 0.05f), 0.45f); Seat(new Vector3(0.45f, 0, 0.05f), 0.45f); break;
                case "furn_armchair": case "furn_armchair_mustard": case "furn_rocking_chair": Seat(new Vector3(0, 0, 0.05f), 0.47f); break;
                case "furn_chair": case "furn_chair_sage": Seat(Vector3.zero, 0.47f); break;
                case "furn_bench": case "furn_garden_bench": Seat(Vector3.zero, 0.47f); break;
                case "furn_piano": Add(SidKind.Easel, "Piano", "Play a tune", new Vector3(0, 0.8f, 0.6f)); break;
                default:
                {
                    // department store pieces: what they do comes with the item (SidDeptItems: use, seats)
                    var dept = SidDeptItems.Get(item); if (dept == null) break;
                    float front = Mathf.Max(0.3f, dept.box.max.z);
                    switch (dept.use)
                    {
                        case "bed": BedWithSeat(); break;
                        case "seat": foreach (var st in dept.seats) Seat(new Vector3(st.x, 0, st.z), st.y); break;
                        case "stove":
                            Add(SidKind.Kitchen, "Stove", "Cook", new Vector3(-0.28f, 0.9f, front + 0.4f), 1.5f);
                            Add(SidKind.Tea, "Kettle", "Make tea", new Vector3(0.3f, 0.9f, front + 0.4f), 1.5f);
                            break;
                        case "sink": Add(SidKind.Sink, "Sink", "Wash dishes", new Vector3(0, 0.9f, front + 0.3f), 1.5f); break;
                        case "sewing": Add(SidKind.Sewing, "Sewing table", "Sew", new Vector3(0, 0.8f, front + 0.2f), 1.6f); break;
                        case "wardrobe": Add(SidKind.Wardrobe, dept.name, "Change clothes", new Vector3(0, 0.8f, front + 0.3f), 1.5f); break;
                    }
                    if (SidHomeEssentials.IsTv(item)) Add(SidKind.Tv, "TV", "Watch TV", new Vector3(0, 0.9f, front + 0.6f), 1.7f);
                    break;
                }
            }
            f.useSpots = spots.ToArray(); f.useNames = names.ToArray();
        }

        // ------------------------------------------------------------ essentials, waking up, quest targets
        /// <summary>Old saves could lose the sewing table, counter, stove or fridge by putting them away: every
        /// function the starter cottage came with is brought back (from the bag if one waits there).</summary>
        static void EnsureEssentials(SidHomeContext ctx)
        {
            var s = SidSave.State; var back = new List<string>();
            foreach (var st in SidDecorCottage.Starters)
            {
                var it = SidCatalog.Get(st.item); if (it == null || string.IsNullOrEmpty(it.essential)) continue;
                bool have = false;
                foreach (var f in Pieces) if (f && f.home == ctx && Role(f) == it.essential) { have = true; break; }
                if (have) continue;
                string id = st.item;
                foreach (var stock in s.inventory) { var si = SidCatalog.Get(stock.id); if (si != null && si.essential == it.essential && stock.count > 0) { id = stock.id; break; } }
                if (s.Count(id) > 0) s.Add(id, -1);
                var pose = FreeSpot(ctx, id, new SidPose { pos = st.pos, yaw = st.yaw, mount = st.mount, wall = -1 });
                var pl = NewPlaced(ctx, id, pose.pos, pose.yaw, pose.mount);
                ctx.items.Add(pl); I.Spawn(ctx, pl); Physics.SyncTransforms();
                back.Add(SidDecorPlacement.Lower(SidCatalog.Name(id)));
            }
            if (back.Count == 0) return;
            Debug.Log("decor: essentials restored to the cottage: " + string.Join(", ", back));
            SidHUD.I?.Toast("Your " + string.Join(" and ", back) + (back.Count > 1 ? " are" : " is") + " back where it belongs in the cottage.", SidUI.Sage, 6);
        }
        static SidPose FreeSpot(SidHomeContext ctx, string id, SidPose want)
        {
            var it = SidCatalog.Get(id); var b = ModelBounds(id);
            if (SidDecorPlacement.Check(ctx, it, b, want, null, null, false) == null) return want;
            for (float r = 0.25f; r <= 3.01f; r += 0.25f)
                for (int k = 0; k < 16; k++)
                {
                    var p = want; float a = k * 22.5f * Mathf.Deg2Rad;
                    p.pos = want.pos + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                    for (int y = 0; y < 4; y++) { p.yaw = want.yaw + 90 * y; if (SidDecorPlacement.Check(ctx, it, b, p, null, null, false) == null) return p; }
                }
            return want;
        }

        /// <summary>Where you wake up: beside the bed you went to sleep in (the nearest one in the home you're in),
        /// or your active home's bed when you dozed off elsewhere.</summary>
        static SidSpawn? WakeSpot()
        {
            var pl = SidPlayer.I; if (!pl) return null;
            Physics.SyncTransforms();
            SidFurniture bed = null; float best = 3.5f;
            var here = SidHomes.Current;
            if (here != null) foreach (var f in Pieces) if (f && f.home == here && Role(f) == "bed") { float d = Vector3.Distance(f.transform.position, pl.transform.position); if (d < best) { best = d; bed = f; } }
            if (!bed) { var home = SidHomes.Active; foreach (var f in Pieces) if (f && f.home == home && Role(f) == "bed" && (!bed || f.item == "furn_bed_double")) bed = f; }
            if (!bed) return null;
            var ctx = bed.home; var b = bed.bounds;
            var tries = new[] { new Vector3(b.max.x + 0.45f, 0, b.center.z + 0.2f), new Vector3(b.min.x - 0.45f, 0, b.center.z + 0.2f), new Vector3(b.center.x, 0, b.max.z + 0.5f) };
            // clear floor is not enough: a nook between the bed and a dresser can be clear and still sealed off
            var fromDoor = SidDecorReach.FromDoor(ctx);
            bool Open(Vector3 w) => ctx.layout.InsideRooms(SidDecorPlacement.XZ(ctx.ToLocal(w)), SidPlayerNavigation.ClearanceRadius) && fromDoor(w);
            foreach (var t in tries)
            {
                var lp = bed.lpos + Quaternion.Euler(0, bed.lyaw, 0) * t; lp.y = 0;
                var world = ctx.ToWorld(lp);
                if (!pl.Navigation.Floor(world, ctx.frame.position.y, out world) || !pl.Navigation.CanLeave(world) || !Open(world)) continue;
                return Beside(world);
            }
            // a bed hemmed in on those sides: any open floor around it, then the front door
            if (pl.Navigation.FindStanding(bed.transform.position, ctx.frame.position.y, bed.transform.position, bed.transform, out var near, 0, Open)) return Beside(near);
            var e = ctx.entrance; e.room = ctx.room; e.interior = ctx.room != null;
            if (pl.Navigation.Floor(e.pos, ctx.frame.position.y, out var door)) e.pos = door;
            return e;
            SidSpawn Beside(Vector3 world)
            {
                var away = world - bed.transform.position; away.y = 0;
                return new SidSpawn { pos = world, yaw = away.sqrMagnitude > 0.01f ? Quaternion.LookRotation(away).eulerAngles.y : ctx.entrance.yaw, room = ctx.room, interior = ctx.room != null };
            }
        }
        /// <summary>Would a standing player overlap something solid here?</summary>
        public static bool Crowded(Vector3 feet)
        {
            if (SidPlayer.I) return !SidPlayer.I.Navigation.Clear(feet);
            int n = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * 0.36f, feet + Vector3.up * 1.42f, SidPlayerNavigation.DefaultRadius, probe, SidDecorPlacement.Mask, QueryTriggerInteraction.Ignore);
            var player = SidPlayer.I ? SidPlayer.I.transform : null;
            for (int i = 0; i < n; i++) if (probe[i] && !(player && probe[i].transform.IsChildOf(player))) return true;
            return false;
        }

        /// <summary>Where a home function is right now (quest markers): the piece itself in the home you're in or
        /// your active home; for a house behind a door you're not in, its front door.</summary>
        public static Vector3? UseSpot(string role)
        {
            SidFurniture pick = null; var here = SidHomes.Current;
            foreach (var f in Pieces) if (f && f.home == here && Role(f) == role) { pick = f; break; }
            if (!pick) { var home = SidHomes.Active; foreach (var f in Pieces) if (f && f.home == home && Role(f) == role) { pick = f; break; } }
            if (!pick) foreach (var f in Pieces) if (f && Role(f) == role) { pick = f; break; }
            if (!pick) return null;
            if (pick.home.room && here != pick.home) return pick.home.outside.pos;
            return pick.transform.position;
        }

        /// <summary>Pictures and fittings that came with a home and block wall space.</summary>
        public static List<SidFixedDecor> FixedDecor(SidHomeContext ctx) => ctx != null && ctx.id == "cottage" ? SidDecorCottage.Fixed : null;

        // ------------------------------------------------------------ decorating entry points
        /// <summary>The home the player is standing in (the cottage also counts from its doorways).</summary>
        public static SidHomeContext HomeHere()
        {
            var p = SidPlayer.I; if (!p) return null;
            var h = SidHomes.Current; if (h != null) return h;
            var w = SidWorld.I; var c = Cottage;
            return c != null && w && w.InHome(p.transform.position) ? c : null;
        }
        public static bool CanDecorateHere
        {
            get { var g = SidGame.I; var p = SidPlayer.I; return I && SidDecor.I && SidDecor.I.CanBegin && g && g.Started && g.Mode == SidGame.GameMode.Play && p && !p.InVehicle && !p.RidingIn && HomeHere() != null; }
        }
        public static void Enter()
        {
            if (!I || !SidDecor.I || !SidDecor.I.CanBegin) return;
            var g = SidGame.I; if (!g || g.Mode != SidGame.GameMode.Play) return;
            var ctx = HomeHere();
            if (ctx == null) { SidHUD.I?.Toast("You can decorate when you're inside your home.", SidUI.Sea, 3); return; }
            SidDecor.I.Begin(ctx);
        }
        public static void Exit() { if (SidDecor.Active) SidDecor.I.End(false); }
        /// <summary>Automated tour hook: as if Q / E had been pressed until view k.</summary>
        public static void TestView(int k) { if (SidDecor.I) SidDecor.I.TestView(k); }

        // ------------------------------------------------------------ paint
        /// <summary>The colours to paint with (SidHomePaint has every part of a home, SH-099).</summary>
        public static Color[] WallPaints => SidHomePaint.Paints;
        public static Color[] FloorPaints => SidHomePaint.FloorPaints;
        public static void ApplyPaint() { ApplyPaint(Cottage); }
        /// <summary>Show a home's colours: the walls, the floor, the trim, the curtains...</summary>
        public static void ApplyPaint(SidHomeContext ctx) => SidHomePaint.Apply(ctx);
        /// <summary>Paint the whole house's walls or floor.</summary>
        public static void SetPaint(SidHomeContext ctx, Color c, bool walls)
        {
            if (ctx == null) return;
            SidHomePaint.Set(ctx, walls ? SidHomePaint.Wall : SidHomePaint.Floor, -1, c);
            ApplyPaint(ctx);
        }

        // ------------------------------------------------------------ cozy rating
        // Stars measure only what you add beyond the home's starter set (the old rating was already full on day one).
        public static readonly int[] Stars = { 40, 100, 180, 280, 400 };
        public static int CozyScore(IEnumerable<SidPlaced> items, Color wall, Color floor)
        {
            var list = items.Select(p => SidCatalog.Get(p.item)).Where(i => i != null && i.id != SidDoormat.Item).ToList();      // (every home has a doormat: it counts for nothing)
            int variety = list.Select(i => i.id).Distinct().Count(), groups = list.Select(i => i.group).Distinct().Count();
            int value = list.Sum(i => Mathf.Min(60, i.price / 10));
            int paint = (wall != Color.white ? 8 : 0) + (floor != Color.white ? 8 : 0);
            return variety * 9 + groups * 14 + value + paint;
        }
        static int StarterScore() => CozyScore(SidDecorCottage.Starters.Select(st => new SidPlaced { item = st.item }), Color.white, Color.white);
        public static int StarsFor(int gain) { int n = 0; foreach (var t in Stars) if (gain >= t) n++; return n; }
        /// <summary>The starter score of a home: the cottage's starter set, or a plot house's furniture the first
        /// time it was seen (kept as a flag so it survives saves).</summary>
        static int Baseline(SidHomeContext ctx)
        {
            if (ctx.id == "cottage") return StarterScore();
            var s = SidSave.State; string key = "cozybase:" + (ctx.id == "cottage" ? "cottage" : "house") + "=";
            var f = s.flags.FirstOrDefault(x => x.StartsWith(key));
            if (f != null && int.TryParse(f.Substring(key.Length), out var v)) return v;
            int now = CozyScore(ctx.items, SidHomePaint.Any(ctx, SidHomePaint.Wall), SidHomePaint.Any(ctx, SidHomePaint.Floor));
            s.SetFlag(key + now);
            return now;
        }
        /// <summary>Cozy points gained in this home beyond its starter set.</summary>
        public static int CozyGain(SidHomeContext ctx)
        {
            if (ctx == null || ctx.items == null || ctx.garden) return 0;      // (a garden has no cozy stars: they are the house's)
            int score = CozyScore(ctx.items, SidHomePaint.Any(ctx, SidHomePaint.Wall), SidHomePaint.Any(ctx, SidHomePaint.Floor));
            return Mathf.Max(0, score - Baseline(ctx));
        }
        /// <summary>What a home's stars are kept under: the house design (Primrose, House 2...), so a new house pays its stars
        /// again, and going back to a design you already decorated doesn't.</summary>
        static string StarKey(SidHomeContext ctx) => ctx.id == "cottage" ? "cottage" : SidHousing.I?.Owned?.type is string t && t.Length > 0 ? t : "house";
        /// <summary>The stars this home has already paid for.</summary>
        public static int PaidStars(SidHomeContext ctx) { if (ctx == null) return 0; string key = StarKey(ctx); CarryStars(SidSave.State, key); return SidSave.State.cozyPaid.Find(p => p.house == key)?.stars ?? 0; }
        /// <summary>Has this house design paid no star yet (a new house: all of them wait)?</summary>
        internal static bool StarsUnpaid(string design) => SidSave.State.cozyPaid.TrueForAll(p => p.house != design);
        /// <summary>Saves from when the stars were paid once for all houses: they were earned in the house you have.</summary>
        internal static void CarryStars(SidState s, string design)
        {
            s.cozyPaid ??= new List<SidCozyPaid>();
            if (s.cozyPaid.Count == 0 && s.cozyStars > 0 && !string.IsNullOrEmpty(design)) s.cozyPaid.Add(new SidCozyPaid { house = design, stars = s.cozyStars });
        }
        /// <summary>The coins the next star of this home pays (0: none is left, or this house has paid it before).</summary>
        public static int NextStarCoins(SidHomeContext ctx)
        {
            if (ctx == null || ctx.guest || ctx.garden) return 0;
            int k = StarsFor(CozyGain(ctx)) + 1; return k <= Stars.Length && k > PaidStars(ctx) ? SidEconomy.CozyStar * k : 0;
        }
        /// <summary>Pay out any newly earned stars (coins + a toast).  Returns the stars this home has now.</summary>
        public static int RewardCozy(SidHomeContext ctx)
        {
            if (ctx == null || ctx.guest || ctx.garden || SidHouseSecurity.IsDraft(ctx)) return ctx != null && !ctx.guest ? PaidStars(ctx) : 0;
            var s = SidSave.State; int stars = StarsFor(CozyGain(ctx)), paid = PaidStars(ctx);
            if (stars > paid)
            {
                int coins = 0; for (int k = paid + 1; k <= stars; k++) coins += SidEconomy.CozyStar * k;
                string key = StarKey(ctx); var row = s.cozyPaid.Find(p => p.house == key); if (row == null) s.cozyPaid.Add(row = new SidCozyPaid { house = key });
                row.stars = stars; s.cozyStars = Mathf.Max(s.cozyStars, stars); s.coins += coins;
                SidAudio.Play("chime_soft", 0.7f, true);
                SidHUD.I?.Toast((ctx.id == "cottage" ? "Your cottage" : "Your house") + " earned " + stars + " cozy star" + (stars > 1 ? "s" : "") + "! +" + coins + " coins", SidUI.Gold, 5);
            }
            return stars;
        }

        // ------------------------------------------------------------ save migration (SidSave.OnMigrate)
        /// <summary>Pre-Update-2.0 saves: cottage furniture moves from world to cottage-frame coordinates; starter
        /// pieces the player never touched take the corrected starter layout (nothing on the hearth, chairs clear
        /// of the table, the fern on the counter) unless something now stands there; and the cozy stars restart
        /// from the starter set.</summary>
        static void Migrate(SidState s)
        {
            if (s.houses != null && s.houses.Count > 0) CarryStars(s, s.houses[0]?.type);
            RetiredCottage(s);
            if (s.schema >= 3 || s.home == null || s.home.Count == 0) return;
            if (!SidDecorCottage.Frame(out var origin, out var yaw)) return;          // converted on spawn instead
            foreach (var p in s.home)
            {
                if (p.local) continue;
                var l = SidDecorCottage.ToLocal(p.Pos, origin, yaw);
                p.lx = l.x; p.ly = Mathf.Abs(l.y) < 0.03f ? 0 : l.y; p.lz = l.z; p.lyaw = Mathf.DeltaAngle(yaw, p.yaw); p.local = true;
                if (string.IsNullOrEmpty(p.mount)) p.mount = DefaultMount(p.item, p.ly);
            }
            var moved = new List<(SidPlaced p, Vector3 pos, float yaw, string mount)>();
            var used = new HashSet<SidPlaced>();
            foreach (var st in SidDecorCottage.Starters)
            {
                if (!st.hasWas) continue;
                var p = s.home.Find(x => !used.Contains(x) && x.item == st.item && Mathf.Abs(x.x - st.was.x) < 0.03f && Mathf.Abs(x.z - st.was.y) < 0.03f && Mathf.Abs(Mathf.DeltaAngle(x.yaw, st.was.z)) < 1.5f);
                if (p == null) continue;
                used.Add(p); moved.Add((p, p.LocalPos, p.lyaw, p.mount));
                p.lx = st.pos.x; p.ly = st.pos.y; p.lz = st.pos.z; p.lyaw = st.yaw; p.mount = st.mount;
            }
            foreach (var m in moved)
                if (Collides(m.p, s.home)) { m.p.lx = m.pos.x; m.p.ly = m.pos.y; m.p.lz = m.pos.z; m.p.lyaw = m.yaw; m.p.mount = m.mount; }
            foreach (var p in s.home) { var w = SidDecorCottage.ToWorld(p.LocalPos, origin, yaw); p.x = w.x; p.y = w.y; p.z = w.z; p.yaw = Mathf.Repeat(yaw + p.lyaw, 360); }
            s.cozyStars = StarsFor(Mathf.Max(0, CozyScore(s.home, s.wallTint, s.floorTint) - StarterScore()));
        }
        /// <summary>Saves from before the starter cottage was retired: what you added to it beyond its starter set waits
        /// in your bag for the house you choose (which comes furnished), and the cottage list is emptied.</summary>
        static void RetiredCottage(SidState s)
        {
            if (!SidWorld.I || SidWorld.I.HasCottage || s.home == null || s.home.Count == 0) return;
            SidDecorCottage.Load();
            var starter = SidDecorCottage.Starters.Select(st => st.item).ToList();
            int bagged = 0;
            foreach (var p in s.home)
            {
                if (p == null || SidCatalog.Get(p.item) == null || starter.Remove(p.item)) continue;
                s.Add(p.item, 1); bagged++;
            }
            s.home.Clear();
            Debug.Log("decor: the starter cottage is gone; " + bagged + " added pieces moved to the bag");
            SidHousing.Note(bagged > 0 ? "The old Bevan Avenue cottage is gone and its lot is free to build on. The " + bagged + " piece" + (bagged > 1 ? "s" : "") + " of furniture you added there " + (bagged > 1 ? "are" : "is") + " in your bag."
                : "The old Bevan Avenue cottage is gone and its lot is free to build on.", SidUI.Sea);
        }
        static readonly Vector2[] qa = new Vector2[4], qb = new Vector2[4];
        /// <summary>Would this saved piece overlap another saved piece (footprints and heights, from the catalogue)?</summary>
        static bool Collides(SidPlaced p, List<SidPlaced> all)
        {
            var a = SidCatalog.Get(p.item); if (a == null) return false;
            SidDecorPlacement.Corners(a.box, p.LocalPos, p.lyaw, 0.012f, qa);
            foreach (var o in all)
            {
                if (o == p) continue; var b = SidCatalog.Get(o.item); if (b == null) continue;
                bool rugA = p.mount == "rug", rugB = o.mount == "rug";
                if (rugA != rugB) continue;
                float a0 = p.ly + a.box.min.y, a1 = p.ly + a.box.max.y, b0 = o.ly + b.box.min.y, b1 = o.ly + b.box.max.y;
                if (!rugA && (a1 <= b0 || b1 <= a0)) continue;
                SidDecorPlacement.Corners(b.box, o.LocalPos, o.lyaw, 0.012f, qb);
                if (SidDecorPlacement.Overlap(qa, qb)) return true;
            }
            return false;
        }
    }
}
