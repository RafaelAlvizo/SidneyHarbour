using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>What grows in one planter the player placed in their garden (a raised bed, a flower border or a fruit tree
    /// plot: SidGardenRules.Planters), found by that planter's id.  Every planter in the garden keeps a record, planted or
    /// not (weeds creep into empty ones too).</summary>
    [Serializable] public class SidGardenPlant
    {
        public string uid = "";          // the planter's SidPlaced.uid in SidGardenData.decor
        public string crop = "";         // the seed item planted there ("" = nothing growing)
        public int growth;               // nights it has grown
        public bool watered;             // watered since the last night
        public int weeds;                // 0..3
        public int untrimmed;            // a rose bush: nights since it was last trimmed (once grown)
        public int dry;                  // nights in a row without water (it wilts from 2)
        public int harvests;             // times picked (a bush or a tree keeps giving)
    }

    /// <summary>The one garden of a house that has a back door (House 2 and House 3), saved on SidHouse.garden so it moves,
    /// renovates and travels online with the house.  It starts as an empty lawn: everything in it - planters, furniture,
    /// fountains, plants - is what the player placed (decor) and grew there (plants).</summary>
    [Serializable] public class SidGardenData
    {
        public int level;                // the size it is now (SidGardenRules.Levels)
        public int unlocked;             // the largest size ever bought: any size up to it is free to go back to
        public int nights;               // nights the garden has lived through (seeds the weeds)
        public int harvested;            // everything ever picked here
        public List<SidGardenPlant> plants = new List<SidGardenPlant>();
        public List<SidPlaced> decor = new List<SidPlaced>();      // everything placed in decorate mode, in the garden frame (planters too)
    }

    /// <summary>What grows in a home garden, the planters to grow it in, how a garden grows bigger, and every gardening action:
    /// pure data rules shared by the solo game, the online host (which applies visitors' actions to the house record) and the
    /// checks.</summary>
    public static class SidGardenRules
    {
        public enum Kind { Leafy, Root, Vine, Berry, Flower, Bush, Tree }
        public enum Act : byte { Plant, Water, Weed, Trim, Harvest, DigUp, Resize }

        public sealed class Crop
        {
            public string seed, product, name, look; public Kind kind; public int nights, regrow, yield;
            public Color leaf, bloom;
            public bool Tree => kind == Kind.Tree;
            public bool Perennial => regrow > 0;
        }

        public static readonly Crop[] Crops =
        {
            new Crop { seed = "seeds_lettuce", product = "lettuce", name = "Butter lettuce", kind = Kind.Leafy, nights = 3, yield = 3, leaf = C(0.55f, 0.82f, 0.42f), bloom = C(0.7f, 0.9f, 0.5f) },
            new Crop { seed = "seeds_carrot", product = "garden_carrots", name = "Carrots", kind = Kind.Root, nights = 4, yield = 3, leaf = C(0.4f, 0.7f, 0.3f), bloom = C(0.95f, 0.55f, 0.2f) },
            new Crop { seed = "seeds_tomato", product = "tomato", name = "Cherry tomatoes", kind = Kind.Vine, nights = 5, regrow = 2, yield = 2, leaf = C(0.34f, 0.6f, 0.3f), bloom = C(0.9f, 0.27f, 0.22f) },
            new Crop { seed = "seeds_strawberry", product = "garden_strawberries", name = "Strawberries", kind = Kind.Berry, nights = 4, regrow = 2, yield = 2, leaf = C(0.36f, 0.64f, 0.3f), bloom = C(0.9f, 0.22f, 0.28f) },
            new Crop { seed = "seeds_sweetpea", product = "sweetpea", name = "Sweet peas", kind = Kind.Flower, look = "sweetpea", nights = 3, yield = 2, leaf = C(0.48f, 0.74f, 0.4f), bloom = C(0.86f, 0.56f, 0.82f) },
            new Crop { seed = "bulbs_tulip", product = "tulips", name = "Tulips", kind = Kind.Flower, look = "tulip", nights = 4, yield = 3, leaf = C(0.45f, 0.7f, 0.42f), bloom = C(0.96f, 0.36f, 0.44f) },
            new Crop { seed = "seeds_dahlia", product = "dahlia", name = "Dahlias", kind = Kind.Flower, look = "dahlia", nights = 6, yield = 2, leaf = C(0.38f, 0.64f, 0.34f), bloom = C(0.96f, 0.46f, 0.4f) },
            new Crop { seed = "seeds_sunflower", product = "sunflower", name = "Sunflowers", kind = Kind.Flower, look = "sunflower", nights = 5, yield = 2, leaf = C(0.4f, 0.66f, 0.3f), bloom = C(0.99f, 0.8f, 0.18f) },
            new Crop { seed = "bush_rose", product = "roses", name = "Rose bush", kind = Kind.Bush, nights = 5, regrow = 2, yield = 2, leaf = C(0.26f, 0.5f, 0.28f), bloom = C(0.88f, 0.28f, 0.42f) },
            new Crop { seed = "sapling_apple", product = "garden_apples", name = "Apple tree", kind = Kind.Tree, nights = 7, regrow = 3, yield = 3, leaf = C(0.36f, 0.62f, 0.3f), bloom = C(0.86f, 0.22f, 0.2f) },
            new Crop { seed = "sapling_pear", product = "pears", name = "Pear tree", kind = Kind.Tree, nights = 8, regrow = 3, yield = 3, leaf = C(0.4f, 0.64f, 0.32f), bloom = C(0.8f, 0.84f, 0.34f) },
        };
        static Color C(float r, float g, float b) => new Color(r, g, b);
        public static Crop Get(string seed)
        {
            if (string.IsNullOrEmpty(seed)) return null;
            foreach (var c in Crops) if (c.seed == seed) return c;
            return null;
        }

        // ------------------------------------------------------------ planters: garden furniture you grow things in
        public sealed class Planter { public string id, name, desc; public int price; public float w, d, h; public bool tree; }
        /// <summary>The pieces that make a planting spot, placed anywhere on the lawn in decorate mode (bought at the
        /// Department Store's Gardening section since SH-076, SidDeptCatalog.Classic).  A raised bed and a long border take seeds, bulbs and rose cuttings; a tree plot a sapling.</summary>
        public static readonly Planter[] Planters =
        {
            new Planter { id = "garden_bed", name = "Raised garden bed", desc = "A cedar bed of good soil for vegetables and flowers.", price = 400, w = 1.2f, d = 1.2f, h = 0.3f },
            new Planter { id = "garden_border", name = "Long flower border", desc = "A long, low bed to edge a lawn or a path.", price = 550, w = 2.4f, d = 0.7f, h = 0.26f },
            new Planter { id = "garden_tree_plot", name = "Fruit tree plot", desc = "A ring of stones round deep soil, for an apple or a pear tree.", price = 600, w = 1.7f, d = 1.7f, h = 0.12f, tree = true },
        };
        public static Planter PlanterOf(string item) { if (string.IsNullOrEmpty(item)) return null; foreach (var p in Planters) if (p.id == item) return p; return null; }
        public static bool IsPlanter(string item) => PlanterOf(item) != null;
        public static SidPlaced PlacedOf(SidGardenData g, string uid) { if (g == null || string.IsNullOrEmpty(uid)) return null; foreach (var d in g.decor) if (d != null && d.uid == uid) return d; return null; }

        /// <summary>The planters as catalogue furniture (SidCatalog.Load): they go in the decorate tray's Planters tab, in gardens only.</summary>
        public static void AddToCatalog(Dictionary<string, SidItem> items)
        {
            foreach (var p in Planters)
                items[p.id] = new SidItem
                {
                    id = p.id, name = p.name, category = "Garden", price = p.price, sell = p.price / 2, furniture = true, desc = p.desc,
                    size = new[] { p.w, p.d }, group = "garden", mount = "floor", surface = "floor", color = p.tree ? new Color(0.55f, 0.4f, 0.28f) : new Color(0.66f, 0.47f, 0.3f),
                    box = new Bounds(new Vector3(0, p.h / 2, 0), new Vector3(p.w, p.h, p.d)), variants = new string[0],
                };
        }

        // ------------------------------------------------------------ size and expansion
        public struct Level { public float w, d; public int price; public string name; }
        /// <summary>The garden's size at each level (metres across and deep, from the house's back wall) and what the next
        /// level costs.  The residential lot never changes: only the garden behind the back door grows.</summary>
        public static readonly Level[] Levels =
        {
            new Level { w = 12, d = 10, price = 0, name = "Starter garden" },
            new Level { w = 16, d = 13, price = 2500, name = "Cottage garden" },
            new Level { w = 20, d = 16, price = 5000, name = "Kitchen garden" },
            new Level { w = 24, d = 19, price = 9000, name = "Orchard garden" },
            new Level { w = 28, d = 22, price = 14000, name = "Grand garden" },
        };
        public static int MaxLevel => Levels.Length - 1;
        public static Level At(int level) => Levels[Mathf.Clamp(level, 0, MaxLevel)];
        public static string Article(string name) => !string.IsNullOrEmpty(name) && "AEIOU".IndexOf(name[0]) >= 0 ? "an" : "a";

        // ------------------------------------------------------------ state
        public static SidGardenPlant Plant(SidGardenData g, string uid)
        {
            if (g == null || string.IsNullOrEmpty(uid)) return null;
            foreach (var p in g.plants) if (p != null && p.uid == uid) return p;
            return null;
        }
        /// <summary>A record for every planter in the garden (and none for anything else); anything unreadable cleared.</summary>
        public static void Normalize(SidGardenData g)
        {
            if (g == null) return;
            g.level = Mathf.Clamp(g.level, 0, MaxLevel);
            g.unlocked = Mathf.Clamp(Mathf.Max(g.unlocked, g.level), 0, MaxLevel);
            if (g.plants == null) g.plants = new List<SidGardenPlant>();
            if (g.decor == null) g.decor = new List<SidPlaced>();
            g.nights = Mathf.Max(0, g.nights);
            var planters = new Dictionary<string, Planter>();
            foreach (var d in g.decor) { var pl = d != null ? PlanterOf(d.item) : null; if (pl != null && !string.IsNullOrEmpty(d.uid)) planters[d.uid] = pl; }
            var seen = new HashSet<string>();
            g.plants.RemoveAll(p => p == null || string.IsNullOrEmpty(p.uid) || !planters.ContainsKey(p.uid) || !seen.Add(p.uid));
            foreach (var uid in planters.Keys) if (!seen.Contains(uid)) g.plants.Add(new SidGardenPlant { uid = uid });
            foreach (var p in g.plants)
            {
                var c = Get(p.crop);
                if (c == null || c.Tree != planters[p.uid].tree) { p.crop = ""; p.growth = 0; p.untrimmed = 0; p.dry = 0; p.harvests = 0; }
                p.weeds = Mathf.Clamp(p.weeds, 0, 3); p.growth = Mathf.Clamp(p.growth, 0, 99);
                p.untrimmed = Mathf.Clamp(p.untrimmed, 0, 99); p.dry = Mathf.Clamp(p.dry, 0, 99);
            }
        }

        /// <summary>The host's clean-up of a garden that came with a house: anything it can't accept (an unknown piece, a bad
        /// pose, too many of them) is dropped rather than turning the whole house away; then Normalize.</summary>
        public static void Sanitize(SidGardenData g)
        {
            if (g == null) return;
            if (g.plants == null) g.plants = new List<SidGardenPlant>();
            if (g.decor == null) g.decor = new List<SidPlaced>();
            var ids = new HashSet<string>();
            g.decor.RemoveAll(d => d == null || string.IsNullOrEmpty(d.uid) || d.uid.Length > 128 || !ids.Add(d.uid) || SidCatalog.Get(d.item) == null || !d.local
                || d.mount != "floor" && d.mount != "rug" && d.mount != "surface"
                || float.IsNaN(d.lx + d.ly + d.lz + d.lyaw) || float.IsInfinity(d.lx + d.ly + d.lz + d.lyaw) || Mathf.Abs(d.lx) > 40 || d.lz < -5 || d.lz > 40 || d.ly < -1 || d.ly > 6);
            if (g.decor.Count > 128) g.decor.RemoveRange(128, g.decor.Count - 128);
            g.plants.RemoveAll(p => p == null || p.crop != null && p.crop.Length > 64 || p.uid != null && p.uid.Length > 128);
            Normalize(g);
        }

        /// <summary>0 seed in the soil, 1 sprout, 2 young, 3 grown, 4 ready to pick.</summary>
        public static int Stage(SidGardenPlant p)
        {
            var c = p != null ? Get(p.crop) : null;
            if (c == null) return -1;
            if (Ready(p)) return 4;
            if (p.growth <= 0) return 0;
            if (p.growth >= c.nights) return 3;          // grown but resting (a bush to trim, a picked tree regrowing)
            return Mathf.Clamp(1 + (p.growth * 3) / Mathf.Max(1, c.nights), 1, 3);
        }
        public static bool Ready(SidGardenPlant p)
        {
            var c = p != null ? Get(p.crop) : null;
            return c != null && p.growth >= c.nights && !NeedsTrim(p);
        }
        /// <summary>A rose bush left untrimmed for three nights after it has grown stops flowering until it is trimmed.</summary>
        public static bool NeedsTrim(SidGardenPlant p) { var c = p != null ? Get(p.crop) : null; return c != null && c.kind == Kind.Bush && p.untrimmed >= 3; }
        public static bool Thirsty(SidGardenPlant p, bool raining) => p != null && Get(p.crop) != null && !p.watered && !raining;
        public static bool Wilting(SidGardenPlant p) => p != null && Get(p.crop) != null && p.dry >= 2;

        /// <summary>Which house permission an action needs from a visitor (the owner may do anything).  Expanding is the
        /// owner's alone.</summary>
        public static SidHouseAction Permission(Act a)
        {
            switch (a)
            {
                case Act.Plant: case Act.DigUp: return SidHouseAction.Decorate;
                case Act.Harvest: return SidHouseAction.Other;
                default: return SidHouseAction.Chores;
            }
        }

        /// <summary>The lawn of a garden this size, in the garden frame (where pieces may stand).</summary>
        public static Rect Lawn(int level) { var L = At(level); return Rect.MinMaxRect(-L.w / 2 + 0.62f, 0.12f, L.w / 2 - 0.62f, L.d - 0.62f); }
        static readonly Vector2[] corners = new Vector2[4];
        /// <summary>How many placed pieces would stand outside the lawn of a garden this size (they must move first).</summary>
        public static int PiecesOutside(SidGardenData g, int level)
        {
            var lawn = Lawn(level); int n = 0;
            foreach (var d in g.decor)
            {
                var it = d != null ? SidCatalog.Get(d.item) : null; if (it == null) continue;
                SidDecorPlacement.Corners(it.box, d.LocalPos, d.lyaw, 0.05f, corners);
                foreach (var c in corners) if (c.x < lawn.xMin - 0.05f || c.x > lawn.xMax + 0.05f || c.y < lawn.yMin - 0.05f || c.y > lawn.yMax + 0.05f) { n++; break; }
            }
            return n;
        }
        /// <summary>What changing the garden to this size costs: nothing up to the largest size already bought, the size's
        /// price for the next one (one size at a time).  -1: not possible.</summary>
        public static int ResizePrice(SidGardenData g, int to)
        {
            if (g == null || to < 0 || to > MaxLevel || to == g.level || to > Mathf.Max(g.unlocked, g.level) + 1) return -1;
            return to > Mathf.Max(g.unlocked, g.level) ? Levels[to].price : 0;
        }

        /// <summary>Apply one gardening action to the planter with this id.  Returns null when it was done (amount/product: what
        /// the gardener gets, or for Resize - item is the new size - the coins it costs), else why it can't be done.</summary>
        public static string Apply(SidGardenData g, Act act, string uid, string item, out int amount, out string product)
        {
            amount = 0; product = "";
            if (g == null) return "This garden isn't available.";
            Normalize(g);
            if (act == Act.Resize)
            {
                if (!int.TryParse(item, out int to) || to < 0 || to > MaxLevel) return "That size isn't available.";
                if (to == g.level) return "Your garden is already that size.";
                int price = ResizePrice(g, to);
                if (price < 0) return "Grow your garden one size at a time.";
                if (to < g.level)
                {
                    int outside = PiecesOutside(g, to);
                    if (outside > 0) return "Move or put away the " + (outside == 1 ? "piece" : outside + " pieces") + " outside the smaller garden first.";
                }
                amount = price; product = to.ToString();
                g.level = to; g.unlocked = Mathf.Max(g.unlocked, to);
                return null;
            }
            var p = Plant(g, uid); var placed = PlacedOf(g, uid); var planter = placed != null ? PlanterOf(placed.item) : null;
            if (p == null || planter == null) return "That planter isn't in this garden any more.";
            var c = Get(p.crop);
            switch (act)
            {
                case Act.Plant:
                {
                    var want = Get(item);
                    if (want == null) return "Those can't be planted here.";
                    if (c != null) return "Something is already growing here.";
                    if (want.Tree != planter.tree) return want.Tree ? "Trees need a fruit tree plot." : "Plant that in a bed or a border.";
                    if (p.weeds > 0) return "Pull the weeds first.";
                    p.crop = want.seed; p.growth = 0; p.watered = false; p.untrimmed = 0; p.dry = 0; p.harvests = 0;
                    product = want.seed;
                    return null;
                }
                case Act.Water:
                    if (c == null) return "Nothing is growing here yet.";
                    if (p.watered) return "Already watered today.";
                    p.watered = true; p.dry = 0; return null;
                case Act.Weed:
                    if (p.weeds <= 0) return "No weeds here.";
                    amount = p.weeds; p.weeds = 0; return null;
                case Act.Trim:
                    if (c == null || c.kind != Kind.Bush || p.growth < c.nights) return "Nothing to trim here.";
                    if (p.untrimmed == 0) return "It's already neatly trimmed.";
                    p.untrimmed = 0; return null;
                case Act.Harvest:
                {
                    if (!Ready(p)) return "It isn't ready to pick yet.";
                    amount = c.yield; product = c.product;
                    g.harvested++;
                    if (c.Perennial) { p.growth = Mathf.Max(1, c.nights - c.regrow); p.harvests++; p.untrimmed = 0; }
                    else { p.crop = ""; p.growth = 0; p.harvests = 0; p.dry = 0; p.untrimmed = 0; p.watered = false; }
                    return null;
                }
                case Act.DigUp:
                    if (c == null) return "Nothing is growing here.";
                    product = c.seed;
                    p.crop = ""; p.growth = 0; p.harvests = 0; p.dry = 0; p.untrimmed = 0; p.watered = false;
                    return null;
            }
            return "That can't be done here.";
        }

        /// <summary>Nights pass: a watered (or rained-on) plant grows one step a night unless the weeds have taken its planter or
        /// a rose bush wants trimming; the water dries up; weeds creep in; a grown rose bush gets shaggier.  Deterministic (the
        /// weeds follow the garden's own night count and the planter's id), so every screen agrees.</summary>
        public static void Night(SidGardenData g, int nights, bool rain)
        {
            if (g == null || nights <= 0) return;
            Normalize(g);
            nights = Mathf.Min(nights, 14);
            for (int n = 0; n < nights; n++)
            {
                bool wet = rain && n == 0;       // a rainy day waters the first night only
                g.nights++;
                foreach (var p in g.plants)
                {
                    var c = Get(p.crop);
                    if (c != null)
                    {
                        bool water = p.watered || wet;
                        p.dry = water ? 0 : Mathf.Min(99, p.dry + 1);
                        bool held = p.weeds >= 2 || NeedsTrim(p);
                        if (water && !held && p.growth < c.nights) p.growth++;
                        if (c.kind == Kind.Bush && p.growth >= c.nights) p.untrimmed = Mathf.Min(99, p.untrimmed + 1);
                    }
                    p.watered = false;
                    if (p.weeds < 3 && Hash(g.nights, p.uid) % 100 < (c != null ? 16 : 24)) p.weeds++;
                }
            }
        }
        /// <summary>A stable hash (the same on every machine and every run, unlike string.GetHashCode).</summary>
        public static uint Hash(int night, string uid)
        {
            unchecked
            {
                uint h = 2166136261;
                h = (h ^ (uint)(night * 7919)) * 16777619;
                foreach (var ch in uid ?? "") h = (h ^ ch) * 16777619;
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return h;
            }
        }

        /// <summary>A cheap fingerprint of everything that shows: the views redraw when it changes.</summary>
        public static int Signature(SidGardenData g)
        {
            if (g == null) return 0;
            unchecked
            {
                int h = 17 * 31 + g.level; h = h * 31 + g.unlocked; h = h * 31 + g.plants.Count; h = h * 31 + g.decor.Count;
                foreach (var p in g.plants) if (p != null) h = h * 31 + PlantSignature(p);
                foreach (var d in g.decor)
                {
                    if (d == null) continue;
                    h = h * 31 + (int)Hash(0, d.uid); h = h * 31 + (int)Hash(0, d.item);
                    h = h * 31 + Mathf.RoundToInt(d.lx * 100); h = h * 31 + Mathf.RoundToInt(d.lz * 100); h = h * 31 + Mathf.RoundToInt(d.lyaw);
                }
                return h;
            }
        }
        public static int PlantSignature(SidGardenPlant p)
        {
            unchecked
            {
                int h = (int)Hash(p.growth, p.uid); h = h * 31 + (int)Hash(0, p.crop); h = h * 31 + (p.watered ? 1 : 0);
                h = h * 31 + p.weeds; h = h * 31 + p.untrimmed; h = h * 31 + p.dry;
                return h;
            }
        }

        /// <summary>A deep copy (snapshots are copied into the live records in place).</summary>
        public static SidGardenData Copy(SidGardenData g) => g == null ? new SidGardenData() : JsonUtility.FromJson<SidGardenData>(JsonUtility.ToJson(g));
        /// <summary>Copy src into dst in place (dst's decor list object is kept: a garden context's item list points at it).</summary>
        public static void CopyInto(SidGardenData src, SidGardenData dst)
        {
            if (dst == null) return;
            var c = Copy(src);
            dst.level = c.level; dst.unlocked = c.unlocked; dst.nights = c.nights; dst.harvested = c.harvested;
            dst.plants.Clear(); dst.plants.AddRange(c.plants);
            dst.decor.Clear(); dst.decor.AddRange(c.decor);
        }

        /// <summary>What decorate mode offers in a garden: the planters, everything from the department store's garden section,
        /// the garden pieces of Woods &amp; Co., and the few indoor pieces that belong on a terrace too.</summary>
        public static bool Outdoor(SidItem it)
        {
            if (it == null || !it.furniture) return false;
            if (it.category == "Garden" || IsPlanter(it.id)) return true;
            switch (it.id)
            {
                case "furn_lantern": case "furn_rocking_chair": case "furn_plant_tall": case "furn_plant_small": case "furn_bench": return true;
            }
            var dept = SidDeptItems.Get(it.id);
            return dept != null && dept.section == "gardening";
        }
        /// <summary>Planters belong in a garden, never indoors.</summary>
        public static bool GardenOnly(SidItem it) => it != null && IsPlanter(it.id);
    }
}
