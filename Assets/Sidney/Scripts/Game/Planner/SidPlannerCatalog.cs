using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SidneyHarbor.Game
{
    /// <summary>Town Planner: finds the selectable objects of the running town and gives each one an id that is
    /// traced to its source definition, so a proposal survives reloads and rebuilds.
    ///
    /// Ids (all positions are the SOURCE positions, in metres, 2 decimals, invariant culture):
    ///   cozy.building/&lt;kit&gt;@x,z          sidney_cozy.json buildings[]          (SidneyCozyTown.Buildings)
    ///   cozy.prop/&lt;id&gt;@x,z               sidney_cozy.json props[]              (SidneyCozyTown.Props)
    ///   layout.prop/&lt;id&gt;@x,z             sidney_layout.json props[]            (SidneyTownBuilder.Props)
    ///   storybook/collider@x,z            sidney_layout.json colliders[] (solid)  (SidneyRebuild.Buildings: a kit on an old building's box)
    ///   cozy.place/&lt;id&gt;                  sidney_cozy.json places[] taxi stand  (SidneyCozyTown.TaxiStands)
    ///   housing.fence/&lt;plot&gt;             sidney_plots.json plots[id]            (SidneyHousing.WhiteFence)
    ///   housing.house/&lt;plot&gt;             a house standing on a plot at runtime  (SidHousing)
    ///   meshy/&lt;name&gt;                     SidneyMeshyExpansion
    ///   gen.dress/&lt;prefab&gt;@x,z           SidneyStreets.Dress (procedural: scene position)
    ///   fittings/&lt;owner&gt;                 exterior fittings of a shop (fascia, window display, door marker)
    ///   old.building/collider@x,z         an old building baked into a merged Buildings_X_Y chunk mesh (its layout collider box)
    ///   scene/&lt;path&gt;@x,z                 a scene object that matched no data entry (placed or moved by a post-build pass)
    /// Scene objects are matched to data entries of the same id one-to-one, nearest first, within a tolerance;
    /// the match distance is recorded so an implementer can see when a post-build pass nudged an object.</summary>
    public sealed partial class SidPlannerCatalog
    {
        public const string Buildings = "Buildings", Homes = "Homes & lots", Fences = "Fences & hedges", Trees = "Trees",
            Plants = "Plants", Furniture = "Street furniture", Mailboxes = "Mailboxes", Cars = "Parked cars", Boats = "Boats",
            Rocks = "Rocks & shore", Fittings = "Facade fittings";
        public static readonly string[] Categories = { Buildings, Homes, Fences, Trees, Plants, Furniture, Mailboxes, Cars, Boats, Rocks, Fittings };

        public const string LayoutFile = "Assets/Sidney/Resources/sidney_layout.json", CozyFile = "Assets/Sidney/Resources/sidney_cozy.json",
            PlotsFile = "Assets/Sidney/Resources/sidney_plots.json", MetaFile = "Assets/Sidney/Resources/sidney_buildings_meta.json";

        public readonly List<PlanItem> Items = new List<PlanItem>();
        public readonly Dictionary<string, PlanItem> ById = new Dictionary<string, PlanItem>();
        public readonly Dictionary<Transform, PlanItem> ByRoot = new Dictionary<Transform, PlanItem>();
        public readonly Dictionary<string, PlanGroup> Groups = new Dictionary<string, PlanGroup>();
        public readonly List<string> Notes = new List<string>();
        public readonly List<PlanFileHash> DataFiles = new List<PlanFileHash>();
        public string DataHash = "", SceneHash = "";
        public int UnmatchedSource, UnmatchedScene;
        readonly HashSet<Renderer> claimed = new HashSet<Renderer>();
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public static string Num(float v) => v.ToString("0.00", Inv);
        public static string At(Vector3 p) => Num(p.x) + "," + Num(p.z);

        // ------------------------------------------------------------------ source data
        class Src { public int index; public string id, array, file, kind, extra; public Vector3 pos; public float yaw; public bool used; }

        static Dictionary<string, object> Load(string resource, string file, List<PlanFileHash> hashes, ref ulong h)
        {
            var ta = Resources.Load<TextAsset>(resource);
            if (!ta) { hashes.Add(new PlanFileHash { file = file, hash = "missing", bytes = 0 }); return null; }
            var bytes = ta.bytes;
            hashes.Add(new PlanFileHash { file = file, hash = SidPlannerMath.Hex(SidPlannerMath.Fnv(bytes)), bytes = bytes.Length });
            h = SidPlannerMath.Fnv(bytes, h);
            return SidneyJson.Parse(ta.text) as Dictionary<string, object>;
        }

        static List<Src> Sources(Dictionary<string, object> data, string array, string file, string kind)
        {
            var list = new List<Src>(); var l = data?.L(array); if (l == null) return list;
            for (int i = 0; i < l.Count; i++)
            {
                if (!(l[i] is Dictionary<string, object> d)) continue;
                string sp = d.S("species", "");
                list.Add(new Src { index = i, id = d.S("id"), array = array, file = file, kind = kind, pos = d.V3("pos"), yaw = d.F("yaw"), extra = sp });
            }
            return list;
        }

        // ------------------------------------------------------------------ scan
        public static SidPlannerCatalog Scan()
        {
            var c = new SidPlannerCatalog();
            try { c.Build(); }
            catch (Exception e) { Debug.LogException(e); c.Notes.Add("ERROR while scanning the town: " + e.Message); }
            return c;
        }

        static Transform Root(string name)
        {
            foreach (var go in SceneManager.GetActiveScene().GetRootGameObjects()) if (go.name == name) return go.transform;
            return null;
        }

        void Build()
        {
            ulong dh = 14695981039346656037UL;
            var layout = Load("sidney_layout", LayoutFile, DataFiles, ref dh);
            var cozy = Load("sidney_cozy", CozyFile, DataFiles, ref dh);
            Load("sidney_plots", PlotsFile, DataFiles, ref dh);
            Load("sidney_buildings_meta", MetaFile, DataFiles, ref dh);
            DataHash = SidPlannerMath.Hex(dh);

            var town = Root("Sidney (town)"); var game = Root("Sidney Game"); var housing = Root("Update 2.0 Housing"); var meshy = Root("Meshy town expansion");
            if (!town) { Notes.Add("ERROR the scene has no 'Sidney (town)' root: nothing to plan."); return; }

            // ---- buildings: the cozy kit (data) and the storybook kit (a rule on the old buildings' collider boxes)
            var cozyBuildings = Sources(cozy, "buildings", CozyFile, "cozy.building");
            var cozyRoot = town.Find("Cozy town/Cozy buildings");
            if (cozyRoot)
            {
                var objs = new List<PlanItem>();
                foreach (Transform t in cozyRoot) objs.Add(Make(t, Buildings, t.name));
                Match(objs, cozyBuildings, 1.5f, "cozy.building", (it, s) =>
                {
                    it.id = "cozy.building/" + s.id + "@" + At(s.pos);
                    it.sourceFile = CozyFile; it.sourceRef = "buildings[" + s.index + "]"; it.sourceKind = "cozy.building";
                    it.name = s.id + " (cozy building)";
                });
            }
            var storyRoot = town.Find("Storybook buildings");
            if (storyRoot)
            {
                var lots = new List<Src>(); var cols = layout?.L("colliders");
                if (cols != null)
                    for (int i = 0; i < cols.Count; i++)
                    {
                        if (!(cols[i] is Dictionary<string, object> d) || d.S("kind", "solid") != "solid" || !d.Has("c")) continue;
                        var cc = d.V3("c"); var s = d.V3("s"); float yaw = d.F("yaw");
                        if (s.y < 3.5f || s.x * s.z < 40) continue;
                        var front = cc + Quaternion.Euler(0, yaw, 0) * Vector3.forward * (s.z / 2);
                        // a two-lot design ("joins": the neighbouring old building's box, House 2) stands in the middle of both
                        // lots along this lot's front (SidneyRebuild.Front)
                        var j = d.L("joins");
                        if (j != null && j.Count >= 2)
                        {
                            var jc = new Vector2(System.Convert.ToSingle(j[0], Inv), System.Convert.ToSingle(j[1], Inv));
                            var other = cols.OfType<Dictionary<string, object>>().FirstOrDefault(o => o != d && o.Has("c") && new Vector2(o.V3("c").x - jc.x, o.V3("c").z - jc.y).magnitude < 0.05f);
                            if (other != null)
                            {
                                var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
                                float off = Vector3.Dot(other.V3("c") - cc, right), ow = other.V3("s").x;
                                float u0 = Mathf.Min(-s.x / 2, off - ow / 2), u1 = Mathf.Max(s.x / 2, off + ow / 2);
                                front += right * ((u0 + u1) / 2);
                            }
                        }
                        lots.Add(new Src { index = i, id = "*", array = "colliders", file = LayoutFile, kind = "storybook", pos = new Vector3(front.x, cc.y, front.z), yaw = yaw, extra = At(cc) });
                    }
                var objs = new List<PlanItem>();
                foreach (Transform t in storyRoot) objs.Add(Make(t, Buildings, t.name));
                Match(objs, lots, 4f, "storybook", (it, s) =>
                {
                    it.id = "storybook/collider@" + s.extra;
                    it.sourceFile = LayoutFile + " (+ SidneyRebuild.Buildings)"; it.sourceRef = "colliders[" + s.index + "] (old building box centred at " + s.extra + ")";
                    it.sourceKind = "storybook"; it.name = it.prefab + " (storybook kit on an old building)";
                    it.sceneNote = "Placed by the rule in SidneyRebuild.Buildings on the old merged building whose collider box is the source; the old building's triangles were cut out of Buildings_* (TOWN_RULES RC1).";
                }, ignoreId: true);
            }
            if (meshy)
            {
                var cottage = meshy.Find("Hazel's seaside cottage");
                if (cottage)
                {
                    var it = Make(cottage, Buildings, "Hazel's seaside cottage");
                    it.id = "meshy/hazels-seaside-cottage"; it.sourceKind = "meshy"; it.sourceFile = "Assets/Sidney/Editor/SidneyMeshyExpansion.cs";
                    it.sourceRef = "the cottage placement in SidneyMeshyExpansion"; it.name = "Hazel's seaside cottage";
                    it.sceneNote = "Shares a footprint with cozy_cottage_9 at (-176.4, -114.83) (TOWN_RULES §7, B10).";
                    Add(it);
                }
            }
            foreach (var it in ItemsIn(Buildings)) if (Mathf.Abs(it.origPos.z) < 55 && (it.sourceKind == "cozy.building" || it.sourceKind == "storybook"))
                    it.protectedNote = "Beacon Avenue building: its transform is one of the protected facades (TOWN_RULES §6.8). Change only with the user's explicit approval.";

            // ---- taxi stands (cozy places)
            var places = cozy?.L("places"); var taxi = town.Find("Cozy town/Taxi stands");
            if (taxi)
                foreach (Transform t in taxi)
                {
                    string pid = t.name.StartsWith("Taxi stand ") ? t.name.Substring(11) : t.name;
                    var it = Make(t, Furniture, "taxi_stand");
                    it.id = "cozy.place/" + pid; it.sourceKind = "cozy.place"; it.sourceFile = CozyFile; it.name = "Taxi stand " + pid;
                    if (places != null) for (int i = 0; i < places.Count; i++) if (places[i] is Dictionary<string, object> d && d.S("id") == pid) { it.sourceRef = "places[" + i + "]"; it.sourceIndex = i; }
                    it.sceneNote = "Taxi stands have three owners today (TOWN_RULES §4, RC4): SidneyCozyTown.TaxiStands, Polish.TaxiStands, TownEnvironment.TaxiStandClearance.";
                    Add(it);
                }

            // ---- props from data (layout + cozy), matched one-to-one by id and nearest source position
            var props = town.Find("Props");
            if (props)
            {
                var objs = new List<PlanItem>();
                void Collect(Transform parent)
                {
                    foreach (Transform t in parent)
                    {
                        if (t.name == "Lamps" && parent == props) { Collect(t); continue; }
                        var cat = PropCategory(t.name); if (cat == null) continue;
                        objs.Add(Make(t, cat, t.name));
                    }
                }
                Collect(props);
                var src = Sources(layout, "props", LayoutFile, "layout.prop").Concat(Sources(cozy, "props", CozyFile, "cozy.prop")).ToList();
                Match(objs, src, 3f, "prop", (it, s) =>
                {
                    it.id = s.kind + "/" + s.id + "@" + At(s.pos);
                    it.sourceKind = s.kind; it.sourceFile = s.file; it.sourceRef = s.array + "[" + s.index + "]";
                    it.name = s.id + (string.IsNullOrEmpty(s.extra) ? "" : " (" + s.extra + ")");
                    if (s.id == "boat" || s.id == "boat_small") it.dynamicPose = true;
                });
                UnmatchedSource += src.Count(s => !s.used);
                if (src.Any(s => !s.used)) Notes.Add(src.Count(s => !s.used) + " prop entries in the data have no object in the scene (removed by a post-build pass, e.g. parked cars deactivated by TownEnvironment.Parking or soft props cleared by SidneyHousing).");
            }

            // ---- procedural garden dressing (SidneyStreets.Dress): no data entry, the scene position is the identity
            var dress = game ? game.Find("Garden dressing") : null;
            if (dress)
                foreach (Transform t in dress)
                {
                    if (t.name == "Meadow tufts") continue;
                    string n = t.name; string cat = n.StartsWith("tree_") ? Trees : n.StartsWith("furn_") ? Furniture : Plants;
                    var it = Make(t, cat, n);
                    it.id = "gen.dress/" + n + "@" + At(it.origPos); it.sourceKind = "gen.dress"; it.sourceFile = "Assets/Sidney/Editor/SidneyStreets.cs (Dress)";
                    it.sourceRef = "procedural (seed 808, reads the previous build's sidney_map.png)"; it.name = n + " (garden dressing)";
                    it.sceneNote = "Procedural: placed by SidneyStreets.Dress, not data. Its position can differ after a rebuild (TOWN_RULES §2.3). Implement as a rule or data, never by coordinates (TOWN_RULES §6.1).";
                    Add(it);
                }

            // ---- housing: white garden fences on vacant plots, and houses standing on plots
            var hs = SidHousing.I;
            if (housing)
                foreach (Transform t in housing)
                {
                    if (!t.name.StartsWith("White garden fence ")) continue;
                    string pid = t.name.Substring("White garden fence ".Length);
                    var it = Make(t, Fences, "white_garden_fence");
                    it.id = "housing.fence/" + pid; it.sourceKind = "housing.fence"; it.sourceFile = PlotsFile + " (+ SidneyHousing.WhiteFence)";
                    it.sourceRef = "plots[id=" + pid + "]"; it.name = "White garden fence " + pid;
                    it.sceneNote = "Generated from the plot frame by SidneyHousing.WhiteFence (no back run today: TOWN_RULES B1). Move or remove the plot, not the fence.";
                    Add(it);
                }
            if (hs && hs.Ready)
                foreach (var p in hs.plots)
                {
                    var root = hs.StandingRoot(p.id); if (!root || ByRoot.ContainsKey(root.transform)) continue;
                    var it = Make(root.transform, Homes, "house");
                    it.id = "housing.house/" + p.id; it.sourceKind = "housing.house"; it.sourceFile = "runtime: SidHousing (the save's house or a resident's house on the plot)";
                    it.sourceRef = "plot " + p.id; it.name = "House on " + (string.IsNullOrEmpty(p.label) ? p.id : p.label);
                    it.sceneNote = "Spawned at runtime from the plot frame; it follows the plot. Change the plot, not the house.";
                    Add(it);
                }

            // ---- exterior fittings of shops and apartment entrances (signs, lanterns, window displays)
            if (game)
            {
                var owners = new List<Transform>();
                var shops = game.Find("Shop interiors"); if (shops) foreach (Transform t in shops) owners.Add(t);
                // (the apartment entrances under "Lived-in pass/Rooms behind doors" are placed at runtime and move between
                //  sessions, so they are not plannable objects)
                var fish = game.Find("Lived-in pass/Fish Market (marker)"); if (fish) owners.Add(fish);
                foreach (var o in owners)
                {
                    // exterior parts only (the rooms sit 30+ m below the town); the pivot is the mean of the parts' own
                    // transforms, which never move (renderer bounds change with lights switching on and off)
                    // rooms (shop rooms, apartments, roof gardens) load and unload their contents: never part of the fittings
                    var ext = o.GetComponentsInChildren<Renderer>(true).Where(r => r is MeshRenderer && Valid(r) && r.transform.position.y > -8f && !claimed.Contains(r) && !r.GetComponentInParent<SidRoom>(true)).ToArray();
                    if (ext.Length == 0) continue;
                    var sum = Vector3.zero; float minY = float.MaxValue;
                    foreach (var r in ext) { sum += r.transform.position; minY = Mathf.Min(minY, r.transform.position.y); }
                    var pivot = sum / ext.Length; pivot.y = minY;
                    var it = new PlanItem { root = o, category = Fittings, prefab = "fittings", renderers = ext, origRot = Quaternion.identity, origYaw = 0,
                        origPos = new Vector3((float)Math.Round(pivot.x, 2), (float)Math.Round(pivot.y, 2), (float)Math.Round(pivot.z, 2)) };
                    it.local = LocalBounds(it);
                    it.id = "fittings/" + Slug(o.parent ? o.parent.name : "") + "/" + Slug(o.name); it.name = "Facade fittings: " + o.name;
                    it.sourceKind = "fittings"; it.sourceFile = o.parent && o.parent.name == "Shop interiors" ? LayoutFile + " pois[kind=shop] (+ SidneyPolish shop fronts)" : "SidneyPolish lived-in pass (rooms behind doors)";
                    it.sourceRef = o.name; it.sceneNote = "Exterior parts only (the room below the town is not moved).";
                    foreach (var r in ext) claimed.Add(r);
                    Add(it);
                }
            }

            // ---- old buildings baked into the merged chunk meshes (a box each, split from the mesh in memory)
            OldBuildings(town, layout);

            BuildGroups(hs);
            if (UnmatchedScene > 0) Notes.Add(UnmatchedScene + " scene objects matched no data entry; their ids use the scene position (prefix 'scene/').");

            // fingerprint of the catalogued town: id + pose (dynamic objects excluded)
            ulong sh = 14695981039346656037UL;
            foreach (var it in Items.Where(i => !i.dynamicPose).OrderBy(i => i.id, StringComparer.Ordinal))
                sh = SidPlannerMath.Fnv(it.id + "|" + Mathf.RoundToInt(it.origPos.x * 100) + "|" + Mathf.RoundToInt(it.origPos.z * 100) + "|" + Mathf.RoundToInt(it.origYaw * 10) + ";", sh);
            SceneHash = SidPlannerMath.Hex(sh);
        }

        public IEnumerable<PlanItem> ItemsIn(string category) => Items.Where(i => i.category == category);

        static string PropCategory(string id)
        {
            switch (id)
            {
                case "wild_tree": case "street_tree": case "garden_tree": case "park_tree": return Trees;
                case "shrub": case "flowerbed_long": case "flowerbed_round": case "planter": case "planter_large": return Plants;
                case "hedge": return Fences;
                case "mailbox_post": return Mailboxes;
                case "parked_car": return Cars;
                case "boat": case "boat_small": return Boats;
                case "boulder": case "driftwood": return Rocks;
                case "bench": case "picnic_table": case "sidney_lamp": case "bin": case "a_board": case "noticeboard": case "heritage_clock":
                case "flagpole": case "sidney_sign": case "beacon_light": case "life_ring": return Furniture;
                default: return null;
            }
        }

        static string Slug(string s)
        {
            var sb = new StringBuilder();
            foreach (char ch in (s ?? "").ToLowerInvariant()) sb.Append(char.IsLetterOrDigit(ch) ? ch : '-');
            return sb.ToString().Trim('-').Replace("--", "-");
        }

        static bool Valid(Renderer r) => r && (r is MeshRenderer) && r.GetComponent<MeshFilter>() && r.GetComponent<MeshFilter>().sharedMesh;

        /// <summary>A catalog entry for a scene root: renderers, original pose and footprint box.</summary>
        PlanItem Make(Transform t, string category, string prefab)
        {
            var rs = t.GetComponentsInChildren<Renderer>(true).Where(r => Valid(r) && !claimed.Contains(r)).ToArray();
            foreach (var r in rs) claimed.Add(r);
            var it = new PlanItem { root = t, category = category, prefab = PrefabName(t, prefab), renderers = rs, origPos = t.position, origRot = t.rotation, origYaw = SidPlannerMath.Yaw360(t.eulerAngles.y) };
            it.hiddenByGame = !t.gameObject.activeInHierarchy;
            it.dynamicPose = t.GetComponentInChildren<HarborFloat>(true) != null;     // boats bob on the water
            it.local = LocalBounds(it);
            return it;
        }

        static string PrefabName(Transform t, string fallback)
        {
            // props are named by their data id; the model is the child (parked cars, boats) or the prop itself
            if (t.childCount == 1 && t.GetChild(0).GetComponentInChildren<MeshFilter>(true) && t.GetComponent<MeshFilter>() == null) return fallback + " (" + t.GetChild(0).name + ")";
            return fallback;
        }

        /// <summary>The footprint box in the item's own (unscaled) frame, from renderer bounds, or from colliders
        /// when the renderers have no bounds yet (inactive objects).</summary>
        static Bounds LocalBounds(PlanItem it)
        {
            var inv = Quaternion.Inverse(it.origRot); bool any = false; var b = new Bounds();
            void Add(Vector3 w) { var l = inv * (w - it.origPos); if (!any) { b = new Bounds(l, Vector3.zero); any = true; } else b.Encapsulate(l); }
            foreach (var r in it.renderers)
            {
                if (!r.gameObject.activeInHierarchy) continue;
                var rb = r.bounds; if (rb.size.sqrMagnitude < 1e-6f || rb.size.magnitude > 400) continue;
                for (int i = 0; i < 8; i++) Add(new Vector3((i & 1) == 0 ? rb.min.x : rb.max.x, (i & 2) == 0 ? rb.min.y : rb.max.y, (i & 4) == 0 ? rb.min.z : rb.max.z));
            }
            if (!any)
                foreach (var col in it.root.GetComponentsInChildren<Collider>(true))
                {
                    Vector3 c, s;
                    if (col is BoxCollider bc) { c = bc.center; s = bc.size; }
                    else if (col is CapsuleCollider cap) { c = cap.center; s = new Vector3(cap.radius * 2, cap.height, cap.radius * 2); }
                    else if (col is SphereCollider sc) { c = sc.center; s = Vector3.one * sc.radius * 2; }
                    else continue;
                    var tr = col.transform;
                    for (int i = 0; i < 8; i++) Add(tr.TransformPoint(c + Vector3.Scale(s / 2, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                }
            if (!any) b = new Bounds(new Vector3(0, 0.5f, 0), Vector3.one);
            // a little thickness so thin things (fences, signs) stay clickable
            b.size = Vector3.Max(b.size, new Vector3(0.3f, 0.3f, 0.3f));
            return b;
        }

        /// <summary>One-to-one match of scene objects to source entries: same id (unless ignoreId), nearest first,
        /// within maxDist on the ground.  Unmatched objects keep a scene-position id.</summary>
        void Match(List<PlanItem> objs, List<Src> src, float maxDist, string label, Action<PlanItem, Src> apply, bool ignoreId = false)
        {
            var pairs = new List<(float d, PlanItem o, Src s)>();
            var byId = new Dictionary<string, List<Src>>();
            foreach (var s in src) { string k = ignoreId ? "*" : s.id; if (!byId.TryGetValue(k, out var l)) byId[k] = l = new List<Src>(); l.Add(s); }
            foreach (var o in objs)
            {
                string key = ignoreId ? "*" : o.prefab.Split(' ')[0];
                if (!byId.TryGetValue(key, out var cands)) continue;
                foreach (var s in cands)
                {
                    float dx = s.pos.x - o.origPos.x, dz = s.pos.z - o.origPos.z, d = Mathf.Sqrt(dx * dx + dz * dz);
                    if (d <= maxDist) pairs.Add((d, o, s));
                }
            }
            var done = new HashSet<PlanItem>();
            foreach (var (d, o, s) in pairs.OrderBy(p => p.d))
            {
                if (s.used || done.Contains(o)) continue;
                s.used = true; done.Add(o);
                o.matchDistance = (float)Math.Round(d, 3); o.sourceIndex = s.index; o.sourcePose = new PlanPose(s.pos, s.yaw);
                apply(o, s);
                if (d > 0.6f) o.sceneNote = (string.IsNullOrEmpty(o.sceneNote) ? "" : o.sceneNote + " ") + "The scene object stands " + d.ToString("F2", Inv) + " m from its data position: a post-build pass moved it (TOWN_RULES §4).";
            }
            foreach (var o in objs)
            {
                if (!done.Contains(o))
                {
                    string parent = o.root.parent ? o.root.parent.name : "";
                    o.id = "scene/" + Slug(parent) + "/" + o.prefab.Split(' ')[0] + "@" + At(o.origPos);
                    o.sourceKind = "scene"; o.sourceFile = "scene only (no " + label + " data entry within " + maxDist + " m)"; o.sourceRef = parent + "/" + o.root.name;
                    o.name = o.prefab + " (no data entry)";
                    o.sceneNote = "Placed or moved by a post-build pass; find its producer in TOWN_RULES §4 before implementing.";
                    UnmatchedScene++;
                }
                Add(o);
            }
        }

        void Add(PlanItem it)
        {
            string id = it.id; int n = 2;
            while (ById.ContainsKey(id)) id = it.id + "~" + n++;
            it.id = id;
            Items.Add(it); ById[id] = it; ByRoot[it.root] = it;
        }

        // ------------------------------------------------------------------ logical structures
        void BuildGroups(SidHousing hs)
        {
            // housing plots: the house with its yard (SidHousePlot.existingHouse / existingYard, set by SidneyHousing.Install),
            // the authored mailbox the game assigns to the plot (SidHousing.AuthoredMailbox), the plot's white fence and
            // any house standing on it at runtime
            if (hs && hs.Ready)
                foreach (var p in hs.plots)
                {
                    var g = new PlanGroup
                    {
                        id = "plot/" + p.id, kind = "housing plot", label = (string.IsNullOrEmpty(p.label) ? p.id : p.label) + " (" + p.id + ")",
                        hasFrame = true, frameCenter = p.center, frameSize = p.size, frameYaw = p.yaw,
                    };
                    if (p.existingHouse)
                    {
                        g.sourceKind = "housing.plot.derived"; g.sourceFile = "derived from the house transform by SidneyHousing.ResidentialPlot";
                        g.sourceRef = "plot " + p.id;
                        g.rule = "SidHousePlot.existingHouse + existingYard (SidneyHousing.Install) + SidHousing.AuthoredMailbox";
                        g.note = "R_ plot ids are made from the house position (x*100, z*100): moving the house renames the plot on the next install. Saved neighbours keyed by the old id must be migrated.";
                    }
                    else
                    {
                        g.sourceKind = "housing.plot"; g.sourceFile = PlotsFile; g.sourceRef = "plots[id=" + p.id + "]";
                        g.rule = "plot frame from sidney_plots.json; 'White garden fence " + p.id + "' (SidneyHousing.WhiteFence); the house standing on the plot (SidHousing)";
                        g.note = "Move the plot's center/yaw in sidney_plots.json and re-run SidneyHousing (Install or AddVacantPlot); the fence, gate and interior follow.";
                    }
                    void Join(Transform t, bool anchor)
                    {
                        if (!t || !ByRoot.TryGetValue(t, out var it) || it.groupId != null) return;
                        it.groupId = g.id; g.members.Add(it.id); if (anchor && g.anchorId == null) g.anchorId = it.id;
                    }
                    if (p.existingHouse) Join(p.existingHouse.transform, true);
                    var standing = hs.StandingRoot(p.id); if (standing) Join(standing.transform, true);
                    if (housingFence(p.id, out var fence)) Join(fence, true);
                    foreach (var y in p.existingYard) if (y) Join(y.transform, false);
                    Transform mail = null; try { mail = hs.AuthoredMailbox(p); } catch { }
                    Join(mail, false);
                    if (g.members.Count == 0) continue;
                    if (g.anchorId == null) g.anchorId = g.members[0];
                    Groups[g.id] = g;
                }
            // facade fittings join the building whose footprint holds them
            foreach (var f in Items.Where(i => i.category == Fittings).ToList())
            {
                PlanItem best = null; float bestD = float.MaxValue;
                foreach (var b in Items)
                {
                    if (b.category != Buildings && b.category != Homes) continue;
                    var l = Quaternion.Inverse(b.origRot) * (f.origPos - b.origPos);
                    var e = b.local; e.Expand(new Vector3(3f, 100, 3f));
                    if (!e.Contains(new Vector3(l.x, e.center.y, l.z))) continue;
                    float d = new Vector2(l.x - b.local.center.x, l.z - b.local.center.z).magnitude;
                    if (d < bestD) { bestD = d; best = b; }
                }
                if (best == null) { f.sceneNote += " No building footprint holds these fittings; they move on their own."; continue; }
                if (best.groupId == null)
                {
                    var g = new PlanGroup { id = "building/" + best.id, kind = "building with facade fittings", label = best.name, anchorId = best.id,
                        sourceKind = best.sourceKind, sourceFile = best.sourceFile, sourceRef = best.sourceRef,
                        rule = "exterior fittings (signs, lanterns, window displays) of a shop or entrance whose parts stand on this building's footprint" };
                    g.members.Add(best.id); best.groupId = g.id; Groups[g.id] = g;
                }
                f.groupId = best.groupId; Groups[best.groupId].members.Add(f.id);
            }
        }

        static bool housingFence(string plotId, out Transform t)
        {
            t = null; var h = Root("Update 2.0 Housing");
            if (h) t = h.Find("White garden fence " + plotId);
            return t;
        }

        public PlanItem Get(string id) => id != null && ById.TryGetValue(id, out var it) ? it : null;
        public PlanGroup Group(string id) => id != null && Groups.TryGetValue(id, out var g) ? g : null;
    }
}
