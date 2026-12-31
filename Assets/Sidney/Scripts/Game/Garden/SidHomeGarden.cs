using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Marks a planter piece in a garden (a raised bed, border or fruit tree plot) and holds what grows in it: the
    /// plant mesh on its soil and its E prompt (SidHomeGarden keeps both up to date).</summary>
    public class SidGardenPlanter : MonoBehaviour
    {
        [NonSerialized] public SidHomeGarden.Garden garden;
        public string uid;
        public SidInteractable use;
        public GameObject growing;
        public int sig = int.MinValue;
    }

    /// <summary>One garden per house that has a back door (House 2 and House 3).  The record lives on the house
    /// (SidHouse.garden).  The house's own back door (its French doors) leads out into it: a room of its own high above the
    /// lot (SidGardenSpace), visible only to whoever is in it, where the player lays everything out in decorate mode - the
    /// planters (raised beds, borders, fruit tree plots) and any garden pieces from the department store - and grows things
    /// in the planters.  Solo, the record is in your save.  Online, the host keeps every house's record
    /// (SidNetPlayer.GardenActRpc applies each action once the house's visitor permissions allow it) and every screen redraws
    /// from the snapshots.  Nights grow it.  One garden of a house per screen: your own house ("own") and each other
    /// player's house you can visit (by its id).</summary>
    public class SidHomeGarden : MonoBehaviour
    {
        public static SidHomeGarden I;
        /// <summary>The gardens float this high over their lots, one level per online room slot.</summary>
        public const float GardenY = 1500, Spacing = 40;

        public sealed class Garden
        {
            public string key;                      // "own", or the shared house id of another player's house
            public bool own;
            public string ownerName = "";
            public SidGardenData data;              // the house's record (your save's, or this screen's copy of the host's)
            public SidHousePlot plot; public SidHouseType type;
            public int slot;
            public SidHomeContext house;            // the house interior this garden opens from
            public SidHomeContext ctx;              // the garden's own context: decorating, SidHomes.Current, permissions
            public SidGardenSpace space;
            public SidInteractable backExit;        // the house's back door from inside ("Go to the garden")
            public Transform backArrive;            // just inside the back door, where the garden's door lets you back in
            public int signature = int.MinValue; public bool rain;
            public string SharedId => ctx != null ? ctx.sharedId : null;
            public string Label => own ? "Your garden" : (string.IsNullOrEmpty(ownerName) ? "A neighbour" : ownerName) + "'s garden";
            public SidRoom Room => space ? space.GetComponent<SidRoom>() : null;
            public int Planters => data.decor.Count(d => d != null && SidGardenRules.IsPlanter(d.item));
            public int Growing => data.plants.Count(p => SidGardenRules.Get(p.crop) != null);
        }

        static readonly Dictionary<string, Garden> gardens = new Dictionary<string, Garden>();
        public static Garden Own => gardens.TryGetValue("own", out var g) ? g : null;
        public static IEnumerable<Garden> All => gardens.Values;
        public static Garden ByKey(string key) => key != null && gardens.TryGetValue(key, out var g) ? g : null;
        public static Garden ByShared(string id) => string.IsNullOrEmpty(id) ? null : gardens.Values.FirstOrDefault(g => g.ctx != null && g.ctx.sharedId == id);
        public static Garden ByContext(SidHomeContext ctx) => ctx == null ? null : gardens.Values.FirstOrDefault(g => g.ctx == ctx);
        /// <summary>The garden of a shared house (the host checks visitors' actions and decorating against it).</summary>
        public static SidHomeContext Context(string sharedId) => ByShared(sharedId)?.ctx;
        /// <summary>Someone at this point is in that house's garden (a little slack for network samples).</summary>
        public static bool InsideGarden(string sharedId, Vector3 world) { var g = ByShared(sharedId); return g != null && g.ctx.Contains(world, -0.6f); }
        /// <summary>The garden whose room is loaded (the one you are standing in), or null.</summary>
        public static Garden Current { get { var r = SidRoom.Current; if (!r) return null; foreach (var g in gardens.Values) if (g.space && g.Room == r) return g; return null; } }
        /// <summary>You are in a garden: outdoors under the town's sky, though behind a door.</summary>
        public static bool InGarden { get { var r = SidRoom.Current; return r && r.GetComponent<SidGardenSpace>(); } }
        public static bool Raining => SidWorld.I && SidWorld.I.rain > 0.2f;
        /// <summary>Only a house with a back door of its own has a garden behind it.</summary>
        public static bool HasGarden(SidHouseType t) => t != null && t.hasBackDoor;

        public static Vector3 Origin(SidHousePlot p, int slot) => new Vector3(p.center.x, GardenY + Mathf.Max(0, slot) * Spacing, p.center.y);
        public static Quaternion Rotation(SidHousePlot p) => Quaternion.Euler(0, p.yaw + 180, 0);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I) return;
            var go = new GameObject("Home gardens"); DontDestroyOnLoad(go);
            I = go.AddComponent<SidHomeGarden>();
        }
        void Awake() { I = this; SidGame.Handlers[SidKind.HomeGarden] = Use; }
        void OnDestroy() { if (I == this) { SidGame.Handlers.Remove(SidKind.HomeGarden); I = null; } }

        // ------------------------------------------------------------ your own house (SidHousing)
        /// <summary>Your house went up (or came back on load, or moved): with a back door, its garden opens behind it.</summary>
        public static void OwnSpawned(SidHousing.House h)
        {
            Remove("own");
            if (h == null || h.save == null || h.ctx == null || !HasGarden(h.type)) return;
            var plan = h.plot.InteriorFor(h.type.interior);
            if (plan == null || !plan.backExit || !plan.backArrive) return;
            if (h.save.garden == null) h.save.garden = new SidGardenData();
            SidGardenRules.Normalize(h.save.garden);
            int slot = SidOnline.InSession && SidHouseSecurity.Own != null ? SidHouseSecurity.Own.slot : 0;
            var g = new Garden { key = "own", own = true, ownerName = SidSave.Settings.playerName, data = h.save.garden, plot = h.plot, type = h.type, slot = slot,
                house = h.ctx, backExit = plan.backExit, backArrive = plan.backArrive };
            Create(g);
        }
        /// <summary>Your house on this lot went (moved, renovated, an online town began or ended).</summary>
        public static void OwnGone(string plotId)
        {
            var g = Own;
            if (g != null && g.plot != null && g.plot.id == plotId) Remove("own");
        }
        /// <summary>Your interior moved to an online room slot (SidHouseSession.MoveOwnRoom): the garden follows, with you if you're in it.</summary>
        public static void MoveOwn(int slot)
        {
            var g = Own; if (g == null || !g.space || g.slot == slot) return;
            var at = Origin(g.plot, slot);
            var delta = at - g.space.transform.position;
            bool inside = SidPlayer.I && g.ctx.Contains(SidPlayer.I.transform.position, -0.6f) && SidRoom.Current == g.Room;
            g.slot = slot;
            g.space.transform.position = at;
            Entrance(g);
            Physics.SyncTransforms();
            if (inside && delta.sqrMagnitude > 0.001f && SidGame.I && SidGame.I.Started)
                SidGame.I.PlaceAt(new SidSpawn { pos = SidPlayer.I.transform.position + delta, yaw = SidPlayer.I.transform.eulerAngles.y, room = g.Room, interior = true });
        }

        // ------------------------------------------------------------ other players' houses (SidHouseSession)
        /// <summary>A visiting copy of another player's house was made: with a back door (that copy's), its garden too.</summary>
        public static void AddGuest(SidSharedHouse data, SidHomeContext house, SidHouse backing, SidHousePlot p, SidHouseType t, SidInteractable backExit, Transform backArrive)
        {
            if (data == null || house == null || backing == null || p == null) return;
            Remove(data.Id);
            if (!HasGarden(t) || !backExit || !backArrive) return;
            if (backing.garden == null) backing.garden = new SidGardenData();
            SidGardenRules.Normalize(backing.garden);
            var g = new Garden { key = data.Id, own = false, ownerName = data.name, data = backing.garden, plot = p, type = t, slot = data.slot,
                house = house, backExit = backExit, backArrive = backArrive };
            Create(g);
        }
        /// <summary>A snapshot of a house arrived: its garden record follows it.</summary>
        public static void Sync(SidSharedHouse data, bool own)
        {
            if (data?.house == null) return;
            var g = own ? Own : ByKey(data.Id);
            if (g == null) return;
            if (own) g.ctx.sharedId = data.Id;
            else g.ownerName = data.name;
            int before = SidGardenRules.Signature(g.data);
            // being decorated here right now: the pieces stay as you're arranging them (Done sends them to the host)
            bool arranging = SidHouseSecurity.Decorating(g.ctx);
            var keep = arranging ? g.data.decor.ToList() : null;
            SidGardenRules.CopyInto(data.house.garden ?? new SidGardenData(), g.data);
            if (arranging) { g.data.decor.Clear(); g.data.decor.AddRange(keep); }
            if (own && SidGardenRules.Signature(g.data) != before) Debug.Log("garden: the host's record of our garden arrived (" + g.data.decor.Count + " pieces, size " + (g.data.level + 1) + (arranging ? ", ornaments kept as you're arranging them" : "") + ")");
            SidGardenRules.Normalize(g.data);
            if (!arranging) SidHome.SyncItems(g.ctx, g.data.decor);
            Redraw(g);
        }
        /// <summary>Your house is no longer shared (the session ended or it moved): the garden is yours alone again.</summary>
        public static void Unshare() { var g = Own; if (g?.ctx != null) g.ctx.sharedId = null; }
        public static void RemoveGuest(string id) => Remove(id);

        // ------------------------------------------------------------ building and taking down
        static void Create(Garden g)
        {
            g.space = SidGardenSpace.Create(g, Origin(g.plot, g.slot), Rotation(g.plot), g.Label + " (" + g.plot.label + ")");
            g.space.Build();
            // the house's own back door goes out into the garden, and the garden's door back to it
            g.backExit.target = g.space.arrive; g.backExit.interior = true;
            g.backExit.verb = "Go to the garden"; g.backExit.label = ""; g.backExit.key = "E";
            g.space.door.target = g.backArrive;
            g.ctx = new SidHomeContext
            {
                id = g.own ? "garden:" + g.plot.id : "garden:online:" + g.key, sharedId = g.house.sharedId, guest = !g.own, garden = true,
                label = g.Label, frame = g.space.frame, layout = g.space.Layout, furnitureRoot = g.space.decorRoot, room = g.Room, items = g.data.decor,
                outside = g.house.outside,
            };
            Entrance(g);
            gardens[g.key] = g;
            if (g.own) SidHomes.Register(g.ctx);                         // SidHome spawns what's placed there from the record
            else { SidHomes.All.Add(g.ctx); SidHome.SyncItems(g.ctx, g.data.decor); }
            g.signature = SidGardenRules.Signature(g.data); g.rain = Raining;
            RefreshPlanters(g);
        }
        static void Entrance(Garden g)
        {
            if (g.ctx == null || !g.space) return;
            g.ctx.entrance = new SidSpawn { pos = g.space.arrive.position, yaw = g.space.arrive.eulerAngles.y, room = g.Room, interior = true };
        }

        static void Remove(string key)
        {
            if (!gardens.TryGetValue(key, out var g)) return;
            gardens.Remove(key);
            var room = g.Room;
            // you were in it: out onto the street in front of the house
            if (room && SidRoom.Current == room && SidGame.I && SidGame.I.Started)
            {
                if (SidDecor.Active && SidDecor.Ctx == g.ctx) SidDecor.I.End(true);
                SidGame.I.PlaceAt(g.ctx.outside);
            }
            if (g.ctx != null)
            {
                if (g.own) SidHomes.Unregister(g.ctx.id);
                else { SidHome.ClearShared(g.ctx); SidHomes.All.Remove(g.ctx); }
            }
            if (g.backExit && g.space && g.backExit.target == g.space.arrive) g.backExit.target = null;
            if (g.space) { g.space.gameObject.SetActive(false); Destroy(g.space.gameObject); }
        }

        /// <summary>Redraw a garden from its record (its size, and what grows in each planter).</summary>
        public static void Redraw(Garden g)
        {
            if (g == null) return;
            SidGardenRules.Normalize(g.data);          // a planter just placed gets its record, one put away takes its plant along
            g.signature = SidGardenRules.Signature(g.data); g.rain = Raining;
            int was = g.space ? g.space.BuiltLevel : -1;
            if (g.space) g.space.Build();
            RefreshPlanters(g);
            // the garden got smaller round you: step back in by the door
            if (was >= 0 && g.space.BuiltLevel < was && Current == g && SidPlayer.I && !SidDecor.Active && !g.ctx.Contains(SidPlayer.I.transform.position, 0.2f) && SidGame.I && SidGame.I.Started)
                SidGame.I.PlaceAt(g.ctx.entrance);
        }

        float tick, saveAt; bool savePending; SidRoom lastRoom;
        void Update()
        {
            if ((tick -= Time.unscaledDeltaTime) <= 0)
            {
                tick = 0.4f;
                bool rain = Raining;
                foreach (var g in gardens.Values)
                {
                    if (g.data == null) continue;
                    int sig = SidGardenRules.Signature(g.data);
                    if (sig != g.signature || rain != g.rain) Redraw(g);
                    else RefreshPlanters(g);        // a planter just placed or moved in decorate mode
                }
                SidGardenLight.Budget(SidSave.Settings.quality == 0 ? 6 : 10);
            }
            if (savePending && Time.unscaledTime >= saveAt && SidGame.I && SidGame.I.Started && SidGame.I.Mode == SidGame.GameMode.Play)
            { savePending = false; SidGame.I.SaveNow(false); }
            // stepping into a garden: what it is, and (the first time) how to lay it out
            var room = SidRoom.Current;
            if (room != lastRoom)
            {
                lastRoom = room;
                var g = Current;
                if (g != null && SidHUD.I) StartCoroutine(Welcome(g));
            }
        }
        static IEnumerator Welcome(Garden g)
        {
            yield return new WaitForSecondsRealtime(0.9f);
            if (Current != g || !SidHUD.I) yield break;
            var L = SidGardenRules.At(g.data.level); var s = SidSave.State;
            if (g.own && !s.Flag("garden_intro"))
            {
                s.SetFlag("garden_intro");
                SidHUD.I.Toast("Your garden is yours to lay out. Press H to decorate: place raised beds, borders and fruit tree plots wherever you like, add garden pieces from the department store, then plant seeds in the beds. You change the garden's size there too.", SidUI.Sage, 9);
            }
            else SidHUD.I.Toast(g.Label + "  ·  " + L.name + ", " + L.w + " × " + L.d + " m", SidUI.Sage, 3);
        }
        static void SaveSoon() { if (!I) return; I.savePending = true; I.saveAt = Time.unscaledTime + 1.5f; }

        // ------------------------------------------------------------ planters: what grows in them, their prompts
        /// <summary>Every planter piece in the garden gets its plants drawn on its soil and an E prompt; redrawn only when
        /// what grows there changes (never while it's in your hands in decorate mode).</summary>
        public static void RefreshPlanters(Garden g)
        {
            if (g?.ctx == null || !SidHome.I) return;
            bool raining = Raining;
            foreach (var f in SidHome.Pieces)
            {
                if (!f || f.home != g.ctx || f.placed == null) continue;
                if (SidGardenLight.IsLight(f.Item)) SidGardenLight.Attach(f);      // lanterns and lamps light the garden at night
                var pl = SidGardenRules.PlanterOf(f.item); if (pl == null) continue;
                if (SidDecor.Held == f) continue;
                var c = f.GetComponent<SidGardenPlanter>();
                if (!c)
                {
                    c = f.gameObject.AddComponent<SidGardenPlanter>();
                    var ug = new GameObject("Tend"); ug.transform.SetParent(f.transform, false); ug.transform.localPosition = new Vector3(0, 0.55f, 0);
                    c.use = ug.AddComponent<SidInteractable>(); c.use.kind = SidKind.HomeGarden; c.use.id = "planter";
                    c.use.radius = Mathf.Max(pl.w, pl.d) / 2 + 0.95f;
                    c.use.available = () => !SidDecor.Active;
                }
                c.garden = g;
                var p = SidGardenRules.Plant(g.data, f.placed.uid);
                int sig = (p != null ? SidGardenRules.PlantSignature(p) : 1) * 2 + (raining ? 1 : 0);
                if (sig == c.sig && c.uid == f.placed.uid && c.growing) continue;
                c.sig = sig; c.uid = f.placed.uid;
                if (c.growing) { c.growing.SetActive(false); Destroy(c.growing); }
                var m = new SidGardenMesh();
                float top = SidGardenMesh.SoilTop(pl);
                bool wet = p != null && SidGardenRules.Get(p.crop) != null && (p.watered || raining);
                if (wet)
                {
                    if (pl.tree) m.Disc(new Vector3(0, top + 0.004f, 0), pl.w * 0.42f, SidGardenMesh.WetSoil, null, 10);
                    else m.Box(new Vector3(0, top + 0.004f, 0), new Vector3(pl.w - 0.16f, 0.01f, pl.d - 0.16f), SidGardenMesh.WetSoil);
                }
                if (p != null)
                {
                    int seed = (int)(SidGardenRules.Hash(1, f.placed.uid) & 0xffff);
                    if (pl.id == "garden_border")
                        foreach (var x in new[] { -pl.w / 4, pl.w / 4 })
                        {
                            if (p.weeds > 0) m.Weeds(new Vector3(x, 0, 0), pl.d, Mathf.Max(1, p.weeds - (x > 0 ? 1 : 0)), top, seed + (x > 0 ? 7 : 0));
                            m.Plant(new Vector3(x, 0, 0), pl.d * 1.05f, p, seed + (x > 0 ? 3 : 0), top);
                        }
                    else
                    {
                        if (p.weeds > 0) m.Weeds(Vector3.zero, pl.tree ? 1.4f : pl.w, p.weeds, top, seed);
                        m.Plant(Vector3.zero, pl.tree ? 1.2f : pl.w, p, seed, top);
                    }
                }
                c.growing = SidGardenMesh.Show(f.transform, "Growing", m.Build("Planter " + f.placed.uid), SidGardenMesh.Toy);
                Prompt(c.use, pl, p, raining);
            }
        }

        /// <summary>The prompt says what E does next: pick, pull weeds, trim, plant, water, or look after it.</summary>
        public static void Prompt(SidInteractable use, SidGardenRules.Planter pl, SidGardenPlant p, bool raining)
        {
            if (!use) return;
            var c = p != null ? SidGardenRules.Get(p.crop) : null;
            if (c == null)
            {
                use.label = pl.name + (p != null && p.weeds > 0 ? " (weedy)" : "");
                use.verb = p != null && p.weeds > 0 ? "Pull weeds" : pl.tree ? "Plant a tree" : "Plant";
                return;
            }
            string state = SidGardenRules.Ready(p) ? "ready!" : SidGardenRules.NeedsTrim(p) ? "needs trimming"
                : p.growth >= c.nights ? "growing more" : "night " + p.growth + "/" + c.nights;
            if (!SidGardenRules.Ready(p) && SidGardenRules.Wilting(p)) state += " · wilting";
            else if (!SidGardenRules.Ready(p)) state += p.watered ? " · watered" : raining ? " · rain-watered" : " · thirsty";
            if (p.weeds > 0) state += " · weeds";
            use.label = c.name + " (" + state + ")";
            use.verb = SidGardenRules.Ready(p) ? "Harvest" : p.weeds > 0 ? "Pull weeds" : SidGardenRules.NeedsTrim(p) ? "Trim"
                : SidGardenRules.Thirsty(p, raining) ? "Water" : c.Perennial || c.Tree ? "Tend" : "Check";
        }

        // ------------------------------------------------------------ the planters' models and tray pictures
        static Transform models;
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();
        /// <summary>The model a planter piece is spawned from (SidHome.Prefab): built once, kept out of sight.</summary>
        public static GameObject PlanterPrefab(string id)
        {
            var pl = SidGardenRules.PlanterOf(id); if (pl == null) return null;
            if (prefabs.TryGetValue(id, out var go) && go) return go;
            if (!models)
            {
                var root = new GameObject("Garden planter models"); root.SetActive(false); DontDestroyOnLoad(root);
                models = root.transform;
            }
            go = new GameObject(id); go.transform.SetParent(models, false);       // (active itself, so copies of it are)
            var m = new SidGardenMesh(); m.Planter(pl, false);
            go.AddComponent<MeshFilter>().sharedMesh = m.Build(pl.name);
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = SidGardenMesh.Toy;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            prefabs[id] = go;
            return go;
        }
        /// <summary>A small picture of a planter for the decorate tray, rendered once from its model.</summary>
        public static Texture2D Icon(string id)
        {
            var pl = SidGardenRules.PlanterOf(id); if (pl == null) return null;
            if (icons.TryGetValue(id, out var tex) && tex) return tex;
            var prefab = PlanterPrefab(id); if (!prefab) return null;
            const int Layer = 31, S = 192;
            var stage = new GameObject("Planter icon stage"); stage.transform.position = new Vector3(0, -5000, 0);
            var copy = Instantiate(prefab, stage.transform, false); copy.layer = Layer;
            // a little sprout in it, so it reads as a planter at a glance
            var m = new SidGardenMesh();
            var demo = new SidGardenPlant { uid = id, crop = pl.tree ? "sapling_apple" : pl.id == "garden_border" ? "bulbs_tulip" : "seeds_lettuce", growth = pl.tree ? 4 : 2 };
            if (pl.id == "garden_border") foreach (var x in new[] { -pl.w / 4, pl.w / 4 }) m.Plant(new Vector3(x, 0, 0), pl.d, demo, 5, SidGardenMesh.SoilTop(pl));
            else m.Plant(Vector3.zero, pl.tree ? 1.2f : pl.w, demo, 5, SidGardenMesh.SoilTop(pl));
            var sprout = SidGardenMesh.Show(stage.transform, "Sprout", m.Build("Icon sprout"), SidGardenMesh.Toy); sprout.layer = Layer;
            var camGo = new GameObject("Planter icon camera"); camGo.transform.SetParent(stage.transform, false);
            var cam = camGo.AddComponent<Camera>(); cam.enabled = false; cam.cullingMask = 1 << Layer; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.orthographic = true; cam.orthographicSize = Mathf.Max(pl.w, pl.d) * 0.62f + (pl.tree ? 0.6f : 0.1f);
            camGo.transform.localPosition = new Vector3(0, 6, -6); camGo.transform.LookAt(stage.transform.position + new Vector3(0, pl.tree ? 0.7f : 0.15f, 0));
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 30;
            var lightGo = new GameObject("Planter icon light"); lightGo.transform.SetParent(stage.transform, false); lightGo.transform.rotation = Quaternion.Euler(50, -30, 0);
            var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.cullingMask = 1 << Layer; light.intensity = 1.1f;
            var rt = RenderTexture.GetTemporary(S, S, 16, RenderTextureFormat.ARGB32);
            var active = RenderTexture.active;
            try
            {
                cam.targetTexture = rt; cam.Render();
                RenderTexture.active = rt;
                tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = id + " icon" };
                tex.ReadPixels(new Rect(0, 0, S, S), 0, 0); tex.Apply();
            }
            finally
            {
                RenderTexture.active = active; cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
                stage.SetActive(false); Destroy(stage);
            }
            icons[id] = tex;
            return tex;
        }

        // ------------------------------------------------------------ the garden's size (from decorate mode)
        /// <summary>The decorate tray's size buttons in your garden: one size smaller or bigger.  Any size up to the largest one
        /// ever bought is free to go back to; only a size never had before is paid for (and asks first).  Shrinking needs
        /// the lawn it gives up to be clear.  Online the decorating is committed first (the host applies the change to the
        /// house record), then decorating resumes.</summary>
        public static void ResizeFromDecorate(int step)
        {
            var g = Own;
            if (g == null || SidDecor.Ctx != g.ctx || step == 0) return;
            int to = g.data.level + Math.Sign(step);
            if (to < 0) { SidHUD.I?.Toast("This is the smallest your garden goes.", SidUI.Sea, 3); return; }
            if (to > SidGardenRules.MaxLevel) { SidHUD.I?.Toast("Your garden is as big as it can be.", SidUI.Sea, 3); return; }
            var L = SidGardenRules.At(to);
            if (to < g.data.level)
            {
                int outside = SidGardenRules.PiecesOutside(g.data, to);
                if (outside > 0) { SidHUD.I?.Toast("Move or put away the " + (outside == 1 ? "piece" : outside + " pieces") + " near the edge first: the " + L.name.ToLowerInvariant() + " is " + L.w + " × " + L.d + " m.", SidUI.Coral, 5); return; }
            }
            int price = SidGardenRules.ResizePrice(g.data, to);
            if (price < 0) return;
            if (price == 0) { if (I) I.StartCoroutine(I.Resizing(g, to)); return; }
            if (SidSave.State.coins < price) { SidHUD.I?.Toast("Growing your garden to " + L.w + " × " + L.d + " m costs " + price + " coins. You have " + SidSave.State.coins + ".", SidUI.Coral, 4); return; }
            SidDecorKit.Ask("Grow your garden?", "Your garden becomes " + SidGardenRules.Article(L.name) + " " + L.name + ": " + L.w + " × " + L.d + " m, for " + price
                + " coins.\nYou only pay once: after this you can make it smaller and bigger again for free. Everything you've placed stays where it is, and your lot in town stays the same size.", SidDecorKit.Px("tree-pine"), "Grow it", () =>
            {
                if (I) I.StartCoroutine(I.Resizing(g, to));
            }, "Not yet", SidDecorKit.Green);
        }
        IEnumerator Resizing(Garden g, int to)
        {
            bool shared = SidOnline.InSession && !string.IsNullOrEmpty(g.SharedId);
            if (!shared)
            {
                yield return null;
                Act(g, SidGardenRules.Act.Resize, "", to.ToString());
                SidDecor.I?.Reframe();
                yield break;
            }
            // online: finish this decorating first (so the host's record and ours agree), resize, and pick decorating up again
            if (SidDecor.Active) SidDecor.I.Finish();
            if (SidDecor.Active) yield break;          // a piece can't stay where it is (Done said which): no resize yet
            float until = Time.unscaledTime + 15;
            while ((SidHouseSecurity.Busy || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Play) && Time.unscaledTime < until) yield return null;
            bool done = false;
            Act(g, SidGardenRules.Act.Resize, "", to.ToString(), () => done = true);
            until = Time.unscaledTime + 12;
            while (!done && Time.unscaledTime < until) yield return null;
            yield return new WaitForSecondsRealtime(0.3f);
            if (Current == g && SidGame.I.Mode == SidGame.GameMode.Play) SidHome.Enter();
        }

        // ------------------------------------------------------------ nights
        /// <summary>The town moved on to a new day (SidWorld.Sleep): solo, your garden grows; online, the host grows every
        /// player's garden and sends the snapshots out.</summary>
        public static void Nights(int nights, bool rain)
        {
            if (nights <= 0) return;
            if (SidOnline.InSession) { SidNetPlayer.GardenNights(nights, rain); return; }
            var g = Own; if (g == null) return;
            SidGardenRules.Night(g.data, nights, rain);
            Redraw(g);
        }

        // ------------------------------------------------------------ using it
        static void Use(SidInteractable t)
        {
            var f = t ? t.GetComponentInParent<SidFurniture>() : null;
            var g = f ? ByContext(f.home) : null;
            if (g == null || f.placed == null) return;
            var pl = SidGardenRules.PlanterOf(f.item); if (pl == null) return;
            string uid = f.placed.uid;
            var p = SidGardenRules.Plant(g.data, uid);
            if (p == null) { SidGardenRules.Normalize(g.data); p = SidGardenRules.Plant(g.data, uid); }
            if (p == null) return;
            var c = SidGardenRules.Get(p.crop);
            if (c != null && SidGardenRules.Ready(p)) Act(g, SidGardenRules.Act.Harvest, uid, "");
            else if (p.weeds > 0) Act(g, SidGardenRules.Act.Weed, uid, "");
            else if (SidGardenRules.NeedsTrim(p)) Act(g, SidGardenRules.Act.Trim, uid, "");
            else if (c == null) SidGardenWindow.Seeds(g, uid, pl);
            else if (SidGardenRules.Thirsty(p, Raining)) Act(g, SidGardenRules.Act.Water, uid, "");
            else if (c.Perennial || c.Tree) SidGardenWindow.Tend(g, uid, p);
            else SidHUD.I?.Toast(c.name + " " + (p.growth >= c.nights ? "are" : "is") + " growing nicely: night " + p.growth + " of " + c.nights + ". Watered plants grow each night.", SidUI.Sage, 3.5f);
        }

        /// <summary>Can you do this here?  (A quick answer for your screen; online the host decides.)</summary>
        public static string Refusal(Garden g, SidGardenRules.Act act)
        {
            if (g == null) return "This garden isn't available.";
            if (act == SidGardenRules.Act.Resize && !g.own) return "Only the owner can change the size of this garden.";
            if (!g.own && SidOnline.InSession && !SidHouseSecurity.Allows(g.SharedId, SidGardenRules.Permission(act)))
                return "The owner hasn't allowed that in their garden.";
            return null;
        }

        /// <summary>Do a gardening action on a planter (its uid): online through the host (the house's permissions apply), else on
        /// your record.  Your bag and purse change once it's done (seeds in, crops out, coins for a bigger garden).</summary>
        public static void Act(Garden g, SidGardenRules.Act act, string uid, string item, Action after = null)
        {
            var why = Refusal(g, act);
            if (why != null) { SidHUD.I?.Toast(why, SidUI.Coral, 4); after?.Invoke(); return; }
            var s = SidSave.State;
            if (act == SidGardenRules.Act.Plant && s.Count(item) <= 0) { SidHUD.I?.Toast("You have no " + SidCatalog.Name(item) + " left.", SidUI.Coral); after?.Invoke(); return; }
            if (act == SidGardenRules.Act.Resize)
            {
                int price = int.TryParse(item, out int to) ? SidGardenRules.ResizePrice(g.data, to) : -1;
                if (price < 0) { SidHUD.I?.Toast("Your garden can't be that size.", SidUI.Sea); after?.Invoke(); return; }
                if (s.coins < price) { SidHUD.I?.Toast("Growing your garden costs " + price + " coins. You have " + s.coins + ".", SidUI.Coral); after?.Invoke(); return; }
            }
            if (SidOnline.InSession && !string.IsNullOrEmpty(g.SharedId) && SidNetPlayer.Local)
            {
                if (SidHouseSecurity.Busy) { after?.Invoke(); return; }
                SidNetPlayer.Local.GardenAct(SidHouseSecurity.AskResult((ok, result) => { if (ok) Done(g, act, item, result); after?.Invoke(); }), g.SharedId, act, uid ?? "", item);
                return;
            }
            if (SidOnline.InSession && !g.own) { SidHUD.I?.Toast("This garden is still connecting. Please try again.", SidUI.Coral); after?.Invoke(); return; }
            why = SidGardenRules.Apply(g.data, act, uid, item, out int amount, out string product);
            if (why != null) { SidHUD.I?.Toast(why, SidUI.Sea, 3); after?.Invoke(); return; }
            Done(g, act, item, amount + "|" + product);
            Redraw(g);
            SaveSoon();
            after?.Invoke();
        }

        /// <summary>The action went through: your bag, purse, a little animation and a note.</summary>
        static void Done(Garden g, SidGardenRules.Act act, string item, string result)
        {
            int amount = 0; string product = "";
            if (!string.IsNullOrEmpty(result))
            {
                var bits = result.Split('|');
                int.TryParse(bits[0], out amount);
                if (bits.Length > 1) product = bits[1];
            }
            var s = SidSave.State; var pl = SidPlayer.I; var hud = SidHUD.I;
            switch (act)
            {
                case SidGardenRules.Act.Plant:
                {
                    var c = SidGardenRules.Get(item);
                    s.Add(item, -1); s.SetFlag("garden_planted");
                    if (pl && pl.body) { pl.body.Kneel(true); if (I) I.StartCoroutine(Unkneel(pl)); }
                    SidAudio.Play("dig", 0.6f);
                    hud?.Toast("Planted " + (c != null ? c.name.ToLowerInvariant() : SidCatalog.Name(item)) + ". Water it each day: it grows every night it has had water.", SidUI.Sage, 4.5f);
                    break;
                }
                case SidGardenRules.Act.Water:
                    pl?.body?.Do(SidCharacter.Action.Interact); SidAudio.Play("water", 0.7f);
                    hud?.Toast("Watered. It'll grow overnight.", SidUI.Sea, 2.5f); break;
                case SidGardenRules.Act.Weed:
                    pl?.body?.Do(SidCharacter.Action.PickUp); SidAudio.Play("pickup", 0.5f);
                    hud?.Toast(amount > 1 ? "Pulled " + amount + " weeds." : "Pulled the weeds.", SidUI.Sage, 2.5f); break;
                case SidGardenRules.Act.Trim:
                    pl?.body?.Do(SidCharacter.Action.Interact); SidAudio.Play("pickup", 0.5f);
                    hud?.Toast("Trimmed the rose bush. It'll flower again.", SidUI.Sage, 3); break;
                case SidGardenRules.Act.Harvest:
                    if (!string.IsNullOrEmpty(product) && amount > 0) s.Add(product, amount);
                    s.SetFlag("garden_harvested");
                    pl?.body?.Do(SidCharacter.Action.PickUp); SidAudio.Play("pickup", 0.7f);
                    hud?.Toast("Harvested " + amount + " × " + SidCatalog.Name(product), SidUI.Gold, 3.5f); break;
                case SidGardenRules.Act.DigUp:
                    SidAudio.Play("dig", 0.6f);
                    hud?.Toast("Dug up the " + (SidGardenRules.Get(product)?.name.ToLowerInvariant() ?? "plant") + ". The planter is free to plant again.", SidUI.Sea, 3.5f); break;
                case SidGardenRules.Act.Resize:
                {
                    if (amount > 0) s.Spend(amount, "Garden expansion", "Your garden");
                    int.TryParse(product, out int to);
                    var L = SidGardenRules.At(to);
                    SidAudio.Play(amount > 0 ? "chime_soft" : "pop", 0.6f, true);
                    hud?.Toast((amount > 0 ? "Your garden grew into " : "Your garden is now ") + SidGardenRules.Article(L.name) + " " + L.name + " (" + L.w + " × " + L.d + " m)."
                        + (amount > 0 ? " From now on you can make it smaller and bigger again for free." : ""), amount > 0 ? SidUI.Gold : SidUI.Sage, 4.5f); break;
                }
            }
        }
        static IEnumerator Unkneel(SidPlayer p) { yield return new WaitForSeconds(1.8f); if (p && p.body) p.body.Kneel(false); }

        // ------------------------------------------------------------ checks
        /// <summary>One line per garden, for test logs.</summary>
        public static string Describe()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var g in gardens.Values)
                sb.Append(g.key).Append(" plot=").Append(g.plot?.id).Append(" house=").Append(g.type?.id).Append(" level=").Append(g.data?.level)
                  .Append(" planters=").Append(g.Planters).Append(" growing=").Append(g.Growing).Append(" pieces=").Append(g.data?.decor.Count)
                  .Append(" shared=").Append(g.SharedId ?? "-").Append('\n');
            return sb.ToString();
        }
    }
}
