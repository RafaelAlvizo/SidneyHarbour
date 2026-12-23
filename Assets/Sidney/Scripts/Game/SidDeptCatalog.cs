using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>One thing for sale in a section of the department store, as the shop shows it: the build's asset
    /// (<see cref="SidDeptItems"/>) with the catalog record the Harbour Office keeps in Firebase on top
    /// (sidneyHarbor/store/items/&lt;id&gt;: name, description, section, category, price, active, sort order).
    /// <see cref="price"/> is null until an administrator sets one: such an item is shown but cannot be bought.</summary>
    public sealed class SidDeptItem
    {
        public string id, name, description, section, room, category;
        /// <summary>Resources paths: the preview picture (a Texture2D) and the placeable model.</summary>
        public string icon, prefab;
        /// <summary>Whole coins, or null while no valid price is set (never a placeholder).</summary>
        public int? price;
        public bool active = true;
        public int order;
        /// <summary>Given away (SH-068): no coins, and it can be taken while no price is set.  From the record's "free" field,
        /// or, without one, the store's own free shelf (<see cref="SidDeptCatalog.FreeShelf"/>), whatever price is set.</summary>
        public bool free;
        /// <summary>SH-076: one of the game's own pieces (the classic range and the garden planters, <see cref="SidDeptCatalog.Classic"/>),
        /// sold at its built-in price.  No Firebase record and no store preview: the shop shows the item's own icon.</summary>
        public bool classic;

        public bool HasPrice => price.HasValue && price.Value > 0;
        public bool IsFree => free;
        /// <summary>This game has the model, so a bought one can be delivered and placed.</summary>
        public bool InThisGame => classic ? SidCatalog.Get(id) != null : SidDeptItems.Get(id) != null;
        /// <summary>Can be bought now: active, a valid price, and a model in this game.</summary>
        public bool Purchasable => active && (free || HasPrice) && InThisGame;
        /// <summary>What it costs now: 0 when free.</summary>
        public int Cost => free ? 0 : HasPrice ? price.Value : 0;
        public string PriceText => free ? "Free" : HasPrice ? price.Value.ToString("N0", CultureInfo.InvariantCulture) + " coins" : "Price coming soon";
    }

    /// <summary>A section of the department store: its id (the interaction point's id in the store), its name, colour and
    /// icon, and its own catalog.</summary>
    public sealed class SidDeptSection
    {
        public string id, name, tagline;
        public Color color;
        /// <summary>Resources paths: the cloud sign's face (the shop window's banner) and the white icon alone.</summary>
        public string sign, icon;
        public readonly List<SidDeptItem> items = new List<SidDeptItem>();
    }

    /// <summary>The five sections of the Sidney Harbour Department Store and their catalogs.
    /// What each section sells comes from Firebase: every record under sidneyHarbor/store/items is one item, keyed by its
    /// permanent id, placed in the section its "section" field names, shown while "active" is not false, and purchasable once
    /// its "price" is a whole number of coins (1 or more).  Administrators change those records on the Harbour Office website;
    /// <see cref="SidDeptCatalogSync"/> reads them when a shop opens (and every 20 s while one is open) and keeps the last copy on
    /// this computer for offline play.  Before the first successful read (or if the store catalog has never been put in
    /// Firebase) the build's own item list is shown with no prices, so nothing can be bought.  The catalog never invents a price.</summary>
    public static class SidDeptCatalog
    {
        public const string Furniture = "furniture", Appliances = "appliances", Cleaning = "cleaning", Gardening = "gardening", Grocery = "grocery";
        /// <summary>The Firebase location of the item records (under SidFirebase.Root).</summary>
        public const string FirebasePath = "store/items";
        public const int MaxPrice = 1000000;

        /// <summary>SH-068: homes start unfurnished, so the store keeps a shelf of free pieces for new neighbours: a stove and a
        /// sink to make tea and wash up, a fridge, a chair, a little table, a lamp, a plant and a few garden things.  An
        /// item here is free unless its Firebase record sets a price or says "free": false (a record's "free": true makes
        /// any item free).</summary>
        public static readonly HashSet<string> FreeShelf = new HashSet<string>
        {
            "dept_kit_retro_range", "dept_kit_sink_cabinet", "dept_kit_sage_fridge", "dept_kit_fruit_bowl",
            "dept_sew_cream_tub_chair", "dept_liv_round_side_table", "dept_liv_lantern_table_lamp", "dept_liv_spiral_pot_plant",
            "dept_bed_ivory_nightstand", "dept_gar_tulip_pot", "dept_gar_black_patio_chair",
        };
        /// <summary>A record's "free" field: true / false, or null when it has none.</summary>
        public static bool? ParseFree(object v)
        {
            if (v is bool b) return b;
            if (v is double d) return d != 0;
            if (v is string s) { s = s.Trim(); if (s.Equals("true", StringComparison.OrdinalIgnoreCase) || s == "1") return true; if (s.Equals("false", StringComparison.OrdinalIgnoreCase) || s == "0") return false; }
            return null;
        }

        /// <summary>Where the catalog on show came from.</summary>
        public enum Source { Bundled, Saved, Live }

        static readonly List<SidDeptSection> sections = new List<SidDeptSection>
        {
            Make(Furniture, "Furniture", "Sofas, tables, beds and everything to make a home cosy", "#E2722E"),
            Make(Appliances, "Appliances", "Kitchen and laundry appliances, big and small", "#2F7FC1"),
            Make(Cleaning, "Cleaning", "Mops, sprays, cloths and fresh-smelling supplies", "#A8448F"),
            Make(Gardening, "Gardening", "Tools, pots, seeds and plants for your garden", "#7E9A2E"),
            Make(Grocery, "Grocery / Food", "Fresh produce, bread and pantry treats", "#E4472F"),
        };

        static SidDeptSection Make(string id, string name, string tagline, string hex)
        {
            string P = char.ToUpperInvariant(id[0]) + id.Substring(1);
            return new SidDeptSection { id = id, name = name, tagline = tagline, color = SidUI.Hex(hex), sign = "DepartmentStore/T_DeptBadge_" + P, icon = "DepartmentStore/T_DeptIcon_" + P };
        }

        static bool loaded;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { loaded = false; CatalogSource = Source.Bundled; Updated = null; Notes.Clear(); Changed = null; foreach (var s in sections) s.items.Clear(); }

        /// <summary>The sections, in the store's order (furniture, appliances, cleaning, gardening, grocery).</summary>
        public static IReadOnlyList<SidDeptSection> Sections { get { EnsureLoaded(); return sections; } }
        public static SidDeptSection Get(string id) { EnsureLoaded(); return sections.FirstOrDefault(s => s.id == id); }
        /// <summary>A shown item by id (any section).</summary>
        public static SidDeptItem Item(string id) { EnsureLoaded(); return sections.SelectMany(s => s.items).FirstOrDefault(i => i.id == id); }

        public static Source CatalogSource { get; private set; } = Source.Bundled;
        /// <summary>When the catalog on show was read from Firebase (null for the build's own list).</summary>
        public static DateTime? Updated { get; private set; }
        /// <summary>Records that were skipped and why (unknown section, no model in this game...), for logs and tests.</summary>
        public static readonly List<string> Notes = new List<string>();
        /// <summary>Raised whenever the catalog on show changes.</summary>
        public static event Action Changed;

        /// <summary>Put an item in a section's catalog (ignored for an unknown section or a duplicate id).</summary>
        public static bool Add(string sectionId, SidDeptItem item)
        {
            var s = Get(sectionId);
            if (s == null || item == null || string.IsNullOrEmpty(item.id) || s.items.Any(i => i.id == item.id)) return false;
            s.items.Add(item);
            return true;
        }

        static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            // the last catalog read from Firebase on this computer, else the build's own list (no prices)
            var saved = SidDeptCatalogSync.ReadCache(out var when);
            if (saved != null) Apply(saved, Source.Saved, when);
            else Apply(null, Source.Bundled, null);
        }

        /// <summary>Show a catalog: <paramref name="remote"/> is the value of sidneyHarbor/store/items (a dictionary of records
        /// by id), or null for the build's own list.</summary>
        public static void Apply(object remote, Source source, DateTime? when)
        {
            loaded = true;
            Notes.Clear();
            var items = Merge(SidDeptItems.All, remote, Notes);
            foreach (var c in Classic()) if (!items.Any(i => i.id == c.id)) items.Add(c);
            foreach (var s in sections) s.items.Clear();
            foreach (var it in items.OrderBy(i => i.order).ThenBy(i => i.name, StringComparer.OrdinalIgnoreCase))
            {
                var s = sections.FirstOrDefault(x => x.id == it.section);
                if (s != null) s.items.Add(it);
            }
            CatalogSource = source; Updated = when;
            foreach (var n in Notes) Debug.Log("Department store catalog: " + n);
            Changed?.Invoke();
        }

        /// <summary>The items to show: every Firebase record that is active, names a known section and has a model in this
        /// game, dressed with the record's fields; or, with no records at all (<paramref name="remote"/> null), every item of the
        /// build without a price.  Pure: the tests call it directly.</summary>
        public static List<SidDeptItem> Merge(IReadOnlyList<SidDeptItemDef> defs, object remote, List<string> notes)
        {
            var outList = new List<SidDeptItem>();
            var byId = new Dictionary<string, SidDeptItemDef>();
            foreach (var d in defs) if (d != null && !string.IsNullOrEmpty(d.id)) byId[d.id] = d;
            if (remote == null)
            {
                foreach (var d in defs)
                    outList.Add(new SidDeptItem { id = d.id, name = d.name, description = d.description, section = d.section, room = d.room, category = d.category, icon = d.preview, prefab = d.prefab, price = null, active = true, order = d.order, free = FreeShelf.Contains(d.id) });
                return outList;
            }
            var records = new List<KeyValuePair<string, object>>();
            if (remote is Dictionary<string, object> dict) records.AddRange(dict);
            else if (remote is List<object> arr) for (int i = 0; i < arr.Count; i++) if (arr[i] is Dictionary<string, object> r) records.Add(new KeyValuePair<string, object>(r.S("id"), r));
            foreach (var kv in records)
            {
                if (!(kv.Value is Dictionary<string, object> r)) { notes?.Add(kv.Key + ": not a record"); continue; }
                string id = kv.Key;
                if (string.IsNullOrEmpty(id)) { notes?.Add("a record without an id"); continue; }
                if (r.ContainsKey("id") && r.S("id") != id) notes?.Add(id + ": its id field says \"" + r.S("id") + "\"; the key is used");
                if (!byId.TryGetValue(id, out var d)) { notes?.Add(id + ": no model for it in this version of the game, not shown"); continue; }
                if (!ParseActive(r.TryGetValue("active", out var av) ? av : null)) continue;
                string section = Str(r, "section") ?? d.section;
                if (!sections.Any(s => s.id == section)) { notes?.Add(id + ": unknown section \"" + section + "\", not shown"); continue; }
                var price = ParsePrice(r.TryGetValue("price", out var pv) ? pv : null);
                // (the free shelf stays free whatever price a record carries; a record says free: false to start charging)
                var free = ParseFree(r.TryGetValue("free", out var fv) ? fv : null) ?? FreeShelf.Contains(id);
                outList.Add(new SidDeptItem
                {
                    id = id, section = section, free = free,
                    name = Str(r, "name") ?? d.name,
                    description = Str(r, "description") ?? d.description,
                    room = Str(r, "room") ?? d.room,
                    category = Str(r, "category") ?? d.category,
                    icon = PreviewKey(Str(r, "previewKey")) ?? d.preview,
                    prefab = d.prefab,
                    price = price,
                    active = true,
                    order = r.TryGetValue("sortOrder", out var ov) && ov is double o ? (int)o : d.order,
                });
            }
            return outList;
        }

        /// <summary>The room filter the classic range sits under in the Furniture section.</summary>
        public const string ClassicRoom = "Classic";
        /// <summary>SH-076: shopping left the home's decorate tray, so the pieces only that tray sold are on the store's shelves now,
        /// at the prices they always had (sidney_catalog.json, SidGardenRules.Planters): the classic range (the old Woods &amp; Co.
        /// furniture) in Furniture under its own "Classic" room, and the planters, the garden bench and the birdbath in Gardening.
        /// Built into the game, so they are on sale whatever the Firebase catalog says (and before it has ever been read).
        /// Pure apart from reading SidCatalog: the audits call it directly.</summary>
        public static List<SidDeptItem> Classic()
        {
            var list = new List<SidDeptItem>();
            int n = 0;
            foreach (var it in SidCatalog.Items.Values.OrderBy(i => i.price).ThenBy(i => i.name, StringComparer.OrdinalIgnoreCase))
            {
                if (it == null || !it.furniture || it.price <= 0 || SidDeptItems.IsDeptItem(it.id)) continue;
                bool planter = SidGardenRules.IsPlanter(it.id), garden = planter || it.category == "Garden";
                string size = it.size != null && it.size.Length >= 2 ? it.size[0].ToString("0.0", CultureInfo.InvariantCulture) + " × " + it.size[1].ToString("0.0", CultureInfo.InvariantCulture) + " m" : null;
                list.Add(new SidDeptItem
                {
                    id = it.id, name = it.name, classic = true, active = true, order = 100000 + n++,
                    section = garden ? Gardening : Furniture,
                    room = garden ? "Garden" : ClassicRoom,
                    category = planter ? "Planters" : garden ? (it.group == "seating" ? "Garden Seating" : "Garden Decor") : ClassicCategory(it.group),
                    description = planter ? it.desc + " Lay it out in your garden, then plant seeds in it."
                        : "A piece from Sidney Harbour's classic range, made to last." + (size != null ? " " + size + "." : ""),
                    price = Math.Min(it.price, MaxPrice),
                });
            }
            return list;
        }
        static string ClassicCategory(string group)
        {
            switch (group)
            {
                case "beds": return "Beds";
                case "seating": return "Seating";
                case "tables": return "Tables";
                case "storage": return "Storage";
                case "lighting": return "Lighting";
                case "plants": return "Plants";
                case "rugs": return "Rugs";
                case "wall": return "Wall Decor";
                case "kitchen_bath": return "Kitchen";
                default: return "Decor";
            }
        }

        static string Str(Dictionary<string, object> r, string key) => r.TryGetValue(key, out var v) && v is string s && !string.IsNullOrWhiteSpace(s) ? s.Trim() : null;
        /// <summary>A preview the record points at, if this game has that picture.</summary>
        static string PreviewKey(string key) => key != null && SidDeptItems.PreviewAt(key) ? key : null;

        /// <summary>A price from the database: a whole number of coins from 1 up, or null (missing, null, 0, negative,
        /// not a number).  Decimals are rounded; numeric text ("120") is accepted.</summary>
        public static int? ParsePrice(object v)
        {
            double p;
            if (v is double d) p = d;
            else if (v is long l) p = l;
            else if (v is int i) p = i;
            else if (v is string s && double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) p = x;
            else return null;
            if (double.IsNaN(p) || double.IsInfinity(p)) return null;
            p = Math.Round(p);
            if (p < 1) return null;
            return (int)Math.Min(p, MaxPrice);
        }

        /// <summary>Shown unless the record says it is not active (false, "false", 0).</summary>
        public static bool ParseActive(object v)
        {
            if (v == null) return true;
            if (v is bool b) return b;
            if (v is double d) return d != 0;
            if (v is string s) return !(s.Trim().Equals("false", StringComparison.OrdinalIgnoreCase) || s.Trim() == "0");
            return true;
        }

        /// <summary>Ask for a fresh copy from Firebase (see <see cref="SidDeptCatalogSync"/>).</summary>
        public static void Refresh(bool force = false) => SidDeptCatalogSync.Request(force);

        /// <summary>One line for the shop's footer: where the prices on show come from.</summary>
        public static string SourceText
        {
            get
            {
                EnsureLoaded();
                switch (CatalogSource)
                {
                    case Source.Live: return "Catalog up to date";
                    case Source.Saved: return "Offline: showing the catalog saved " + (Updated.HasValue ? Updated.Value.ToLocalTime().ToString("d MMM, HH:mm", CultureInfo.InvariantCulture) : "earlier");
                    default: return SidDeptCatalogSync.Busy ? "Checking the catalog..." : "Prices are not available yet";
                }
            }
        }
    }
}
