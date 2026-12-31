using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>One department store item as this build ships it: the asset side of a catalog entry (its model, preview picture
    /// and how it is placed at home).  Read from Resources/DepartmentStore/dept_items.json, which the editor writes when it
    /// installs the item models (SidneyDeptItems.Install).  The <see cref="id"/> is permanent: it is the item's Firebase key
    /// (sidneyHarbor/store/items/&lt;id&gt;), its inventory id, and the name of its prefab and preview.</summary>
    public sealed class SidDeptItemDef
    {
        public string id, name, section, room, category, description;
        /// <summary>Resources paths of the prefab (the placeable model) and of the preview picture (a Texture2D).</summary>
        public string prefab, preview;
        /// <summary>floor | rug | wall | surface | any | ceiling (hangs from the ceiling: placed by picking the floor under it).</summary>
        public string mount = "floor";
        public string group = "misc";
        public int order;
        /// <summary>The model's bounds in the prefab (pivot on the floor, front +z).</summary>
        public Bounds box;
        public float surfaceTop;
        public Rect surfaceRect;
        /// <summary>What the piece does at home: bed, seat, stove, sink, sewing, wardrobe, fridge (or empty).</summary>
        public string use = "";
        /// <summary>Sit points for <see cref="use"/> seat (x, z in the prefab; y = seat height).</summary>
        public Vector3[] seats = new Vector3[0];
    }

    /// <summary>The department store items of this build (the asset side; prices, availability and the shown catalog come from
    /// Firebase through <see cref="SidDeptCatalog"/>).  Every item is also registered as a piece of furniture in
    /// <see cref="SidCatalog"/> (price 0 there: it is sold only by the store), so a bought item sits in the bag, shows in the
    /// decorating tray and is placed, saved and shared online like any other furniture.</summary>
    public static class SidDeptItems
    {
        public const string Manifest = "DepartmentStore/dept_items";
        /// <summary>Hanging pieces (mount ceiling) are placed by picking the floor under them; their model hangs from this height
        /// in the prefab and is lifted to the room's real ceiling once placed (<see cref="SidDeptCeilingMount"/>).</summary>
        public const float CeilingHeight = 2.5f;

        static List<SidDeptItemDef> list;
        static Dictionary<string, SidDeptItemDef> byId;
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, Texture2D> previews = new Dictionary<string, Texture2D>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { list = null; byId = null; prefabs.Clear(); previews.Clear(); }

        public static IReadOnlyList<SidDeptItemDef> All { get { Load(); return list; } }
        public static SidDeptItemDef Get(string id) { Load(); return id != null && byId.TryGetValue(id, out var d) ? d : null; }
        public static bool IsDeptItem(string id) => Get(id) != null;

        static void Load()
        {
            if (list != null) return;
            list = new List<SidDeptItemDef>(); byId = new Dictionary<string, SidDeptItemDef>();
            var ta = Resources.Load<TextAsset>(Manifest);
            if (!ta) { Debug.LogWarning("SidDeptItems: no " + Manifest + ".json in this build (install the department store items)"); return; }
            try { Parse(ta.text, list); }
            catch (Exception e) { Debug.LogWarning("SidDeptItems: " + Manifest + ".json could not be read: " + e.Message); list.Clear(); }
            foreach (var d in list) if (!string.IsNullOrEmpty(d.id) && !byId.ContainsKey(d.id)) byId[d.id] = d;
        }

        /// <summary>Read a manifest text into <paramref name="into"/> (also used by the editor's checks).</summary>
        public static void Parse(string json, List<SidDeptItemDef> into)
        {
            var root = (Dictionary<string, object>)SidneyJson.Parse(json);
            foreach (var o in root.L("items"))
            {
                if (!(o is Dictionary<string, object> d)) continue;
                float[] Arr(string k) => d.L(k)?.Select(x => x is double v ? (float)v : 0f).ToArray();
                var def = new SidDeptItemDef
                {
                    id = d.S("id"), name = d.S("name"), section = d.S("section"), room = d.S("room"), category = d.S("category"),
                    description = d.S("description"), prefab = d.S("prefab"), preview = d.S("preview"), mount = d.S("mount", "floor"),
                    group = d.S("group", "misc"), order = d.I("order"), surfaceTop = d.F("surfaceTop"), use = d.S("use"),
                };
                var b = Arr("box");
                def.box = b != null && b.Length == 6 ? new Bounds(new Vector3(b[0] + b[3], b[1] + b[4], b[2] + b[5]) / 2, new Vector3(b[3] - b[0], b[4] - b[1], b[5] - b[2]))
                    : new Bounds(new Vector3(0, 0.4f, 0), new Vector3(0.8f, 0.8f, 0.8f));
                var r = Arr("surfaceRect"); if (r != null && r.Length == 4) def.surfaceRect = Rect.MinMaxRect(r[0], r[1], r[2], r[3]);
                var seats = d.L("seats");
                if (seats != null)
                    def.seats = seats.OfType<List<object>>().Where(s => s.Count >= 3)
                        .Select(s => new Vector3(s[0] is double x ? (float)x : 0, s[2] is double h ? (float)h : 0.45f, s[1] is double z ? (float)z : 0)).ToArray();
                if (!string.IsNullOrEmpty(def.id)) into.Add(def);
            }
        }

        /// <summary>The placeable model (null when this build has none for the id).</summary>
        public static GameObject Prefab(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (prefabs.TryGetValue(id, out var p)) return p;
            var d = Get(id);
            p = d != null && !string.IsNullOrEmpty(d.prefab) ? Resources.Load<GameObject>(d.prefab) : null;
            prefabs[id] = p;
            return p;
        }

        /// <summary>A preview picture by Resources path (cached; null when missing).</summary>
        public static Texture2D PreviewAt(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (previews.TryGetValue(path, out var t)) return t;
            t = Resources.Load<Texture2D>(path);
            previews[path] = t;
            return t;
        }
        public static Texture2D Preview(string id) => PreviewAt(Get(id)?.preview);

        /// <summary>SidCatalog.Load: every item becomes a piece of furniture (bag, decorating tray, placement, saves).  Price 0 in
        /// the furniture catalogue: the department store sells it at the price the Harbour Office sets (<see cref="SidDeptCatalog"/>),
        /// nobody else does.</summary>
        internal static void AddToCatalog(Dictionary<string, SidItem> items)
        {
            foreach (var d in All)
            {
                if (items.ContainsKey(d.id)) continue;
                var it = new SidItem
                {
                    id = d.id, name = d.name, category = string.IsNullOrEmpty(d.room) ? "Department store" : d.room, price = 0, sell = 0, furniture = true,
                    surface = d.mount, desc = d.description, size = new[] { Mathf.Max(0.05f, d.box.size.x), Mathf.Max(0.05f, d.box.size.z) },
                    color = SidUI.Hex("#E9D8BE"),
                };
                it.group = string.IsNullOrEmpty(d.group) ? "misc" : d.group;
                it.mount = d.mount == "ceiling" ? "floor" : (d.mount == "floor" || d.mount == "rug" || d.mount == "wall" || d.mount == "surface" || d.mount == "any" ? d.mount : "floor");
                it.hangs = d.mount == "ceiling";
                it.essential = "";
                it.box = d.box;
                it.surfaceTop = d.surfaceTop;
                it.surfaceRect = d.surfaceRect;
                it.wallY = 0;
                items[d.id] = it;
            }
        }
    }
}
