using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>One planting spot of a home garden: a raised bed (spot id &lt; 100) or a fruit tree spot (100 and up), with
    /// what grows there.  Every spot the garden's level has unlocked keeps a record, planted or not (weeds grow in empty
    /// beds too).</summary>
    [Serializable] public class SidGardenPlant
    {
        public int spot;                 // SidGardenRules.Spots id
        public string crop = "";         // the seed item planted there ("" = nothing growing)
        public int growth;               // nights it has grown
        public bool watered;             // watered since the last night
        public int weeds;                // 0..3
        public int untrimmed;            // a bush: nights since it was last trimmed (once grown)
        public int dry;                  // nights in a row without water (it wilts from 2)
        public int harvests;             // times picked (a bush or a tree keeps giving)
    }

    /// <summary>The one garden of a house (saved on SidHouse.garden, so it moves, renovates and travels online with the
    /// house).  Both the full garden behind the house's garden door and the small garden in the yard outside are drawn
    /// from this one record: there is no second garden.</summary>
    [Serializable] public class SidGardenData
    {
        public int level;                // expansion level (SidGardenRules.Levels)
        public int nights;               // nights the garden has lived through (seeds the weeds)
        public int hedge;                // nights since the hedges were last trimmed
        public int harvested;            // everything ever picked here
        public List<SidGardenPlant> plants = new List<SidGardenPlant>();
        public List<SidPlaced> decor = new List<SidPlaced>();      // furniture and ornaments, in the garden frame (decorate mode)
    }

    /// <summary>What grows in a home garden, how a garden grows bigger, and every gardening action: pure data rules shared by
    /// the solo game, the online host (which applies visitors' actions to the house record) and the checks.</summary>
    public static class SidGardenRules
    {
        public enum Kind { Leafy, Root, Vine, Berry, Flower, Bush, Tree }
        public enum Act : byte { Plant, Water, Weed, Trim, Harvest, DigUp, Expand, TrimHedges, WaterAll }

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

        // ------------------------------------------------------------ size and expansion
        public struct Level { public float w, d; public int price; public string name; }
        /// <summary>The garden's size at each level (metres across and deep, from the house's back wall) and what the next
        /// level costs.  The residential lot never changes: only the full garden behind the garden door grows.</summary>
        public static readonly Level[] Levels =
        {
            new Level { w = 12, d = 10, price = 0, name = "Starter garden" },
            new Level { w = 16, d = 13, price = 250, name = "Cottage garden" },
            new Level { w = 20, d = 16, price = 500, name = "Kitchen garden" },
            new Level { w = 24, d = 19, price = 900, name = "Orchard garden" },
            new Level { w = 28, d = 22, price = 1400, name = "Grand garden" },
        };
        public static int MaxLevel => Levels.Length - 1;
        public static Level At(int level) => Levels[Mathf.Clamp(level, 0, MaxLevel)];
        /// <summary>The rain barrel (water every bed at once) comes with the Kitchen garden.</summary>
        public const int RainBarrelLevel = 2;
        public const float BedSize = 1.2f, BedPitch = 1.9f, TreeRadius = 1.1f;     // (0.7 m paths between the beds)
        const float Hedge = 0.6f;            // the hedges' depth inside the garden's edge

        public struct Spot { public int id; public Vector2 pos; public bool tree; }
        static readonly Dictionary<int, List<Spot>> spots = new Dictionary<int, List<Spot>>();
        static readonly Vector2[] TreeSpots =
        {
            new Vector2(3.6f, 7.4f), new Vector2(3.6f, 10.6f), new Vector2(6.8f, 7.4f), new Vector2(6.8f, 10.6f), new Vector2(3.6f, 13.8f),
            new Vector2(6.8f, 13.8f), new Vector2(10.0f, 7.4f), new Vector2(10.0f, 10.6f), new Vector2(10.0f, 13.8f), new Vector2(3.6f, 17.0f),
            new Vector2(6.8f, 17.0f), new Vector2(10.0f, 17.0f),
        };
        /// <summary>The planting spots a garden of this level has, in the garden frame (x across, z away from the house):
        /// raised beds in a block left of the path, fruit tree spots to the right.  A spot never moves when the garden
        /// grows (it only grows outwards at the sides and the back), so plants stay where they were planted.</summary>
        public static List<Spot> Spots(int level)
        {
            level = Mathf.Clamp(level, 0, MaxLevel);
            if (spots.TryGetValue(level, out var list)) return list;
            list = new List<Spot>();
            var L = At(level);
            float maxX = L.w / 2 - Hedge, maxZ = L.d - Hedge;
            for (int c = 0; c < 6; c++)
                for (int r = 0; r < 7; r++)
                {
                    var p = new Vector2(-1.75f - BedPitch * c, 3.4f + BedPitch * r);
                    if (Mathf.Abs(p.x) + BedSize / 2 > maxX + 0.01f || p.y + BedSize / 2 > maxZ + 0.01f) continue;
                    list.Add(new Spot { id = c * 10 + r, pos = p });
                }
            for (int i = 0; i < TreeSpots.Length; i++)
            {
                var p = TreeSpots[i];
                if (p.x + TreeRadius > maxX + 0.01f || p.y + TreeRadius > maxZ + 0.01f) continue;
                list.Add(new Spot { id = 100 + i, pos = p, tree = true });
            }
            spots[level] = list;
            return list;
        }
        public static bool FindSpot(int level, int id, out Spot spot)
        {
            foreach (var s in Spots(level)) if (s.id == id) { spot = s; return true; }
            spot = default; return false;
        }
        public static int BedCount(int level) { int n = 0; foreach (var s in Spots(level)) if (!s.tree) n++; return n; }
        public static int TreeCount(int level) { int n = 0; foreach (var s in Spots(level)) if (s.tree) n++; return n; }

        // ------------------------------------------------------------ state
        public static SidGardenPlant Plant(SidGardenData g, int spot)
        {
            if (g == null) return null;
            foreach (var p in g.plants) if (p != null && p.spot == spot) return p;
            return null;
        }
        /// <summary>A record for every spot the level has unlocked (and none for others); anything unreadable cleared.</summary>
        public static void Normalize(SidGardenData g)
        {
            if (g == null) return;
            g.level = Mathf.Clamp(g.level, 0, MaxLevel);
            if (g.plants == null) g.plants = new List<SidGardenPlant>();
            if (g.decor == null) g.decor = new List<SidPlaced>();
            g.hedge = Mathf.Clamp(g.hedge, 0, 99); g.nights = Mathf.Max(0, g.nights);
            var seen = new HashSet<int>();
            g.plants.RemoveAll(p => p == null || !FindSpot(g.level, p.spot, out _) || !seen.Add(p.spot));
            foreach (var s in Spots(g.level)) if (!seen.Contains(s.id)) g.plants.Add(new SidGardenPlant { spot = s.id });
            g.plants.Sort((a, b) => a.spot.CompareTo(b.spot));
            foreach (var p in g.plants)
            {
                var c = Get(p.crop);
                FindSpot(g.level, p.spot, out var s);
                if (c == null || c.Tree != s.tree) { p.crop = ""; p.growth = 0; p.untrimmed = 0; p.dry = 0; p.harvests = 0; }
                p.weeds = Mathf.Clamp(p.weeds, 0, 3); p.growth = Mathf.Clamp(p.growth, 0, 99);
                p.untrimmed = Mathf.Clamp(p.untrimmed, 0, 99); p.dry = Mathf.Clamp(p.dry, 0, 99);
            }
        }

        /// <summary>The host's check of a garden sent with a house: sizes, known crops, sane numbers and placeable decor.</summary>
        public static bool Valid(SidGardenData g)
        {
            if (g == null || g.plants == null || g.decor == null) return false;
            if (g.level < 0 || g.level > MaxLevel || g.plants.Count > 80 || g.decor.Count > 96) return false;
            foreach (var p in g.plants)
                if (p == null || p.crop != null && p.crop.Length > 64 || !string.IsNullOrEmpty(p.crop) && Get(p.crop) == null
                    || p.growth < 0 || p.growth > 99 || p.weeds < 0 || p.weeds > 3) return false;
            var ids = new HashSet<string>();
            foreach (var d in g.decor)
            {
                if (d == null || string.IsNullOrEmpty(d.uid) || d.uid.Length > 128 || !ids.Add(d.uid) || SidCatalog.Get(d.item) == null || !d.local
                    || d.mount != "floor" && d.mount != "rug" && d.mount != "surface") return false;
                if (float.IsNaN(d.lx + d.ly + d.lz + d.lyaw) || float.IsInfinity(d.lx + d.ly + d.lz + d.lyaw) || Mathf.Abs(d.lx) > 40 || d.lz < -5 || d.lz > 40 || d.ly < -1 || d.ly > 6) return false;
            }
            return true;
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
            if (g.decor.Count > 96) g.decor.RemoveRange(96, g.decor.Count - 96);
            g.plants.RemoveAll(p => p == null || p.crop != null && p.crop.Length > 64);
            if (g.plants.Count > 80) g.plants.RemoveRange(80, g.plants.Count - 80);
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
        /// <summary>The hedges look shaggy after four nights untrimmed (inside and in the yard outside).</summary>
        public static bool HedgesOvergrown(SidGardenData g) => g != null && g.hedge >= 4;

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

        /// <summary>Apply one gardening action.  Returns null when it was done (amount/product: what the gardener gets, or
        /// for Expand the coins it costs, for WaterAll the beds watered), else why it can't be done.</summary>
        public static string Apply(SidGardenData g, Act act, int spot, string item, out int amount, out string product)
        {
            amount = 0; product = "";
            if (g == null) return "This garden isn't available.";
            Normalize(g);
            if (act == Act.Expand)
            {
                if (g.level >= MaxLevel) return "Your garden is as big as it can be.";
                amount = Levels[g.level + 1].price;
                g.level++; Normalize(g);
                return null;
            }
            if (act == Act.TrimHedges)
            {
                if (g.hedge < 2) return "The hedges are already neat.";
                g.hedge = 0; return null;
            }
            if (act == Act.WaterAll)
            {
                if (g.level < RainBarrelLevel) return "The rain barrel comes with the " + Levels[RainBarrelLevel].name + ".";
                foreach (var q in g.plants) if (Get(q.crop) != null && !q.watered) { q.watered = true; amount++; }
                return amount > 0 ? null : "Everything is already watered.";
            }
            var p = Plant(g, spot);
            if (p == null || !FindSpot(g.level, spot, out var s)) return "That spot isn't part of this garden.";
            var c = Get(p.crop);
            switch (act)
            {
                case Act.Plant:
                {
                    var want = Get(item);
                    if (want == null) return "Those can't be planted here.";
                    if (c != null) return "Something is already growing here.";
                    if (want.Tree != s.tree) return want.Tree ? "Trees need a tree spot." : "Plant that in a garden bed.";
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
                    amount = c.yield;
                    product = c.product;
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

        /// <summary>Nights pass: a watered (or rained-on) plant grows one step a night unless the weeds have taken its bed or
        /// a rose bush wants trimming; the water dries up; weeds creep into the beds; a grown bush and the hedges get
        /// shaggier.  Deterministic (the weeds follow the garden's own night count), so every screen agrees.</summary>
        public static void Night(SidGardenData g, int nights, bool rain)
        {
            if (g == null || nights <= 0) return;
            Normalize(g);
            nights = Mathf.Min(nights, 14);
            for (int n = 0; n < nights; n++)
            {
                bool wet = rain && n == 0;       // a rainy day waters the first night only
                g.nights++; g.hedge = Mathf.Min(99, g.hedge + 1);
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
                    if (p.weeds < 3 && Hash(g.nights, p.spot) % 100 < (c != null ? 16 : 24)) p.weeds++;
                }
            }
        }
        static uint Hash(int night, int spot)
        {
            unchecked
            {
                uint h = 2166136261;
                h = (h ^ (uint)(night * 7919)) * 16777619; h = (h ^ (uint)(spot * 104729 + 17)) * 16777619;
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
                int h = 17 * 31 + g.level; h = h * 31 + g.hedge; h = h * 31 + g.plants.Count; h = h * 31 + g.decor.Count;
                foreach (var p in g.plants)
                {
                    if (p == null) continue;
                    h = h * 31 + p.spot; h = h * 31 + (p.crop ?? "").GetHashCode(); h = h * 31 + p.growth; h = h * 31 + (p.watered ? 1 : 0);
                    h = h * 31 + p.weeds; h = h * 31 + p.untrimmed; h = h * 31 + p.dry;
                }
                foreach (var d in g.decor)
                {
                    if (d == null) continue;
                    h = h * 31 + (d.uid ?? "").GetHashCode(); h = h * 31 + (d.item ?? "").GetHashCode();
                    h = h * 31 + Mathf.RoundToInt(d.lx * 100); h = h * 31 + Mathf.RoundToInt(d.lz * 100); h = h * 31 + Mathf.RoundToInt(d.lyaw);
                }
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
            dst.level = c.level; dst.nights = c.nights; dst.hedge = c.hedge; dst.harvested = c.harvested;
            dst.plants.Clear(); dst.plants.AddRange(c.plants);
            dst.decor.Clear(); dst.decor.AddRange(c.decor);
        }

        /// <summary>Garden furniture and ornaments decorate mode offers outside: everything from the department store's garden
        /// section, the garden pieces of Woods &amp; Co., and the few indoor pieces that belong on a terrace too.</summary>
        public static bool Outdoor(SidItem it)
        {
            if (it == null || !it.furniture) return false;
            if (it.category == "Garden") return true;
            switch (it.id)
            {
                case "furn_lantern": case "furn_rocking_chair": case "furn_plant_tall": case "furn_plant_small": case "furn_bench": return true;
            }
            var dept = SidDeptItems.Get(it.id);
            return dept != null && dept.section == "gardening";
        }
    }
}
