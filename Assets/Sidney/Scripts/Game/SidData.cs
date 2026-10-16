using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    [Serializable] public class SidStock { public string id; public int count; }
    [Serializable] public class SidPlaced { public string uid, item; public float x, y, z, yaw; public Vector3 Pos => new Vector3(x, y, z); }
    [Serializable] public class SidFriend { public string id; public int points; public int lastTalk = -1, lastGift = -1; public bool met; public int Hearts => Mathf.Clamp(points / 100, 0, 10); }
    [Serializable] public class SidQuest { public string id; public int stage; public bool done; public string target, data; public int reward; }
    [Serializable] public class SidPlot { public int index; public string crop = ""; public int planted = -1, watered = -1, growth; }

    [Serializable]
    public class SidSettings
    {
        public float music = 0.55f, sfx = 0.8f, ambience = 0.7f, voice = 0.9f, mouse = 1.0f, textScale = 1.0f;
        public bool invertY, reduceMotion, highContrast, subtitles = true, alwaysRun, showMinimap = true, cameraBob, firstPerson;
        public int quality = 2;
        public int fps = 60;              // frame-rate cap (30 / 60); v-sync on: no more running the GPU flat out
        public string playerName = "Alex";
        public int hero = 1;              // last chosen playable character (title screen shows them)
    }

    [Serializable]
    public class SidLook
    {
        public int hair = 0, skin = 1;
        public int hero = 1;              // stable save indices: 0 Leo, 1 Mia, 2 Alex (see SidLooks.Heroes)
        public Color hairColor = new Color(0.37f, 0.23f, 0.15f), top = new Color(0.9f, 0.87f, 0.81f), bottom = new Color(0.24f, 0.3f, 0.39f), shoes = new Color(0.42f, 0.29f, 0.2f);
    }

    /// <summary>The whole save game.</summary>
    [Serializable]
    public class SidState
    {
        public int version = 2;
        public int coins = 150, day = 1;
        public float minutes = 8 * 60 + 30;
        public Vector3 position; public float yaw; public bool hasPosition;
        public Vector3 carPos; public float carYaw; public bool hasCar; public bool inCar;
        public List<SidStock> inventory = new List<SidStock>();
        public List<SidPlaced> home = new List<SidPlaced>();
        public List<SidFriend> friends = new List<SidFriend>();
        public List<SidQuest> quests = new List<SidQuest>();
        public List<SidPlot> garden = new List<SidPlot>();
        public List<string> flags = new List<string>();
        public List<string> journal = new List<string>();
        public int quiltsMade, fishCaught, coffeesServed, dishesWashed, flowersArranged, thimblesFound;
        public int weather;               // 0 clear, 1 cloudy, 2 rain
        public int weatherChoice;         // 0 forecast, 1 sunny, 2 light rain, 3 heavy rain
        public SidLook look = new SidLook();
        public Color wallTint = Color.white, floorTint = Color.white;   // cottage paint (decorate mode)
        public int cozyStars;

        public int Count(string id) => inventory.Find(s => s.id == id)?.count ?? 0;
        public void Add(string id, int n)
        {
            var s = inventory.Find(x => x.id == id);
            if (s == null) { s = new SidStock { id = id }; inventory.Add(s); }
            s.count = Mathf.Clamp(s.count + n, 0, 999);
            if (s.count == 0) inventory.Remove(s);
        }
        public bool Spend(int c) { if (coins < c) return false; coins -= c; return true; }
        public bool Flag(string f) => flags.Contains(f);
        public void SetFlag(string f) { if (!flags.Contains(f)) flags.Add(f); }
        public SidFriend Friend(string id)
        {
            var f = friends.Find(x => x.id == id);
            if (f == null) { f = new SidFriend { id = id }; friends.Add(f); }
            return f;
        }
        public SidQuest Quest(string id) => quests.Find(q => q.id == id);
        public float Hours => minutes / 60f;
        public string Clock
        {
            get
            {
                int m = Mathf.FloorToInt(minutes) % (24 * 60); int h = m / 60, mm = m % 60;
                return string.Format("{0}:{1:00} {2}", h % 12 == 0 ? 12 : h % 12, mm - mm % 10, h < 12 ? "am" : "pm");
            }
        }
        public string DayName => new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" }[(day - 1) % 7];
        public string Season => new[] { "Spring", "Summer", "Autumn", "Winter" }[((day - 1) / 28) % 4];
        public int DayOfSeason => (day - 1) % 28 + 1;
    }

    public static class SidSave
    {
        public static SidState State = new SidState();
        public static SidSettings Settings = new SidSettings();
        // Automated tours must never replace the player's save or accessibility settings.
        static string Dir
        {
            get
            {
                var args = Environment.GetCommandLineArgs();
                bool importedHeroAudit = args.Contains("-sidneyImportedHeroAudit");
                bool expansionAudit = args.Contains("-sidneyExpansionAudit");
                bool qualityAudit = args.Contains("-sidneyQualityAudit");
                if (!args.Contains("-sidneyShots") && !args.Contains("-sidneyPolishAudit") && !importedHeroAudit && !expansionAudit && !qualityAudit)
                {
                    // Portable saves stay beside the game on its drive. Preserve existing
                    // progress by copying only the two legacy files on the first launch.
                    string portable=Path.GetFullPath(Path.Combine(Application.dataPath,"..","UserData"));
                    if(!Directory.Exists(portable))
                    {
                        Directory.CreateDirectory(portable);
                        foreach(string file in new[]{"sidney_save.json","sidney_settings.json"})
                        {
                            string legacy=Path.Combine(Application.persistentDataPath,file);
                            if(File.Exists(legacy))File.Copy(legacy,Path.Combine(portable,file),false);
                        }
                    }
                    return portable;
                }
                string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "Reports", "Sidney", expansionAudit ? "ExpansionAudit/TestSave" : importedHeroAudit ? "ImportedHeroAudit/TestSave" : qualityAudit ? "QualityPass/TestSave" : "TestSave"));
                Directory.CreateDirectory(path);
                return path;
            }
        }
        static string SavePath => Path.Combine(Dir, "sidney_save.json");
        static string SettingsPath => Path.Combine(Dir, "sidney_settings.json");
        public static bool HasSave => File.Exists(SavePath);

        public static void LoadSettings()
        {
            try { if (File.Exists(SettingsPath)) Settings = JsonUtility.FromJson<SidSettings>(File.ReadAllText(SettingsPath)) ?? new SidSettings(); }
            catch (Exception e) { Debug.LogWarning("settings: " + e.Message); Settings = new SidSettings(); }
        }
        public static void SaveSettings()
        {
            try { File.WriteAllText(SettingsPath, JsonUtility.ToJson(Settings, true)); } catch (Exception e) { Debug.LogWarning(e.Message); }
        }
        public static bool Load()
        {
            try
            {
                if (!File.Exists(SavePath)) return false;
                var s = JsonUtility.FromJson<SidState>(File.ReadAllText(SavePath));
                if (s == null || s.version != 2) return false;
                State = s; return true;
            }
            catch (Exception e) { Debug.LogWarning("save: " + e.Message); return false; }
        }
        public static void Save()
        {
            try
            {
                string tmp = SavePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(State, true));
                if (File.Exists(SavePath)) File.Delete(SavePath);
                File.Move(tmp, SavePath);
            }
            catch (Exception e) { Debug.LogWarning("save failed: " + e.Message); }
        }
        public static void NewGame(string name, SidLook look)
        {
            State = new SidState { look = look ?? new SidLook() };
            Settings.playerName = string.IsNullOrWhiteSpace(name) ? "Alex" : name.Trim();
            State.Add("fabric_cream", 1); State.Add("thread", 1); State.Add("seeds_sweetpea", 3); State.Add("seeds_lettuce", 3);
        }
    }

    [Serializable] public class SidItem { public string id, name, category, surface, desc; public int price, sell; public float[] size; public bool furniture; public Color color = Color.white; }

    /// <summary>Everything that can be owned: furniture (from sidney_catalog.json) and goods.</summary>
    public static class SidCatalog
    {
        static Dictionary<string, SidItem> items;
        public static Dictionary<string, SidItem> Items { get { if (items == null) Load(); return items; } }
        public static SidItem Get(string id) => Items.TryGetValue(id ?? "", out var i) ? i : null;
        public static string Name(string id) => Get(id)?.name ?? id;

        static void G(string id, string name, string cat, int price, string desc, Color c, int sell = -1)
            => items[id] = new SidItem { id = id, name = name, category = cat, price = price, sell = sell < 0 ? price / 2 : sell, desc = desc, color = c };

        static void Load()
        {
            items = new Dictionary<string, SidItem>();
            var ta = Resources.Load<TextAsset>("sidney_catalog");
            if (ta)
            {
                var root = (Dictionary<string, object>)SidneyJson.Parse(ta.text);
                foreach (var o in root.L("items"))
                {
                    var d = (Dictionary<string, object>)o;
                    var sz = d.L("size");
                    var it = new SidItem { id = d.S("id"), name = d.S("name"), category = d.S("category"), surface = d.S("surface"), price = d.I("price"), furniture = true,
                        size = sz != null ? sz.Select(x => (float)(double)x).ToArray() : new[] { 1f, 1f } };
                    it.sell = it.price / 2;
                    it.desc = it.category + " · " + it.size[0].ToString("0.0") + " × " + it.size[1].ToString("0.0") + " m";
                    items[it.id] = it;
                }
            }
            // fabrics (Needle & Thread)
            G("fabric_cream", "Cream calico", "Fabric", 18, "Soft unbleached cotton. Goes with everything.", new Color(0.93f, 0.89f, 0.8f));
            G("fabric_rose", "Rose garden print", "Fabric", 22, "Faded pink roses on ivory.", new Color(0.86f, 0.55f, 0.56f));
            G("fabric_sea", "Sea-glass cotton", "Fabric", 22, "The green-blue of the Haro Strait in June.", new Color(0.52f, 0.73f, 0.7f));
            G("fabric_navy", "Harbour navy", "Fabric", 20, "Deep navy twill, like the marina at dusk.", new Color(0.2f, 0.27f, 0.39f));
            G("fabric_mustard", "Mustard flannel", "Fabric", 24, "Warm and cosy, for autumn quilts.", new Color(0.8f, 0.6f, 0.23f));
            G("fabric_sage", "Sage linen", "Fabric", 26, "Quiet, earthy, a little bit fancy.", new Color(0.62f, 0.7f, 0.6f));
            G("fabric_berry", "Berry gingham", "Fabric", 22, "Picnic-blanket checks.", new Color(0.62f, 0.25f, 0.33f));
            G("fabric_sky", "Sky chambray", "Fabric", 20, "Light, airy, a summer staple.", new Color(0.62f, 0.75f, 0.86f));
            G("thread", "Spool of thread", "Notions", 6, "Strong cotton thread. One quilt needs one spool.", new Color(0.9f, 0.85f, 0.75f));
            G("batting", "Wool batting", "Notions", 14, "The warm middle layer of a quilt.", new Color(0.96f, 0.95f, 0.9f));
            // food & drink
            G("coffee", "Cup of coffee", "Food", 5, "From Beacon Bakery. Smells wonderful.", new Color(0.45f, 0.3f, 0.2f));
            G("scone", "Blueberry scone", "Food", 4, "Rosa's famous scones.", new Color(0.85f, 0.68f, 0.45f));
            G("bread", "Sourdough loaf", "Food", 7, "Crusty, still warm.", new Color(0.8f, 0.6f, 0.35f));
            G("picnic", "Picnic basket", "Food", 0, "Sandwiches, scones and lemonade for a sunny afternoon.", new Color(0.75f, 0.6f, 0.4f), 30);
            G("tea", "London fog", "Food", 5, "Earl grey latte with vanilla.", new Color(0.7f, 0.6f, 0.5f));
            // fresh market produce
            G("apples", "Bag of apples", "Food", 6, "Crunchy Saanich apples.", new Color(0.86f, 0.3f, 0.28f));
            G("carrots", "Bunch of carrots", "Food", 4, "Sweet, with their green tops on.", new Color(0.95f, 0.55f, 0.2f));
            G("eggs", "Free-range eggs", "Food", 7, "A half dozen from a farm up the peninsula.", new Color(0.95f, 0.9f, 0.8f));
            G("cheese", "Island cheddar", "Food", 12, "Aged, crumbly and sharp.", new Color(0.98f, 0.82f, 0.4f));
            G("milk", "Bottle of milk", "Food", 5, "In a proper glass bottle.", new Color(0.97f, 0.97f, 0.95f));
            G("strawberries", "Strawberries", "Food", 9, "A punnet, still warm from the sun.", new Color(0.9f, 0.25f, 0.3f));
            // Golden Lantern (Chinese kitchen)
            G("dumplings", "Pork & chive dumplings", "Food", 9, "Six pan-fried dumplings with black vinegar.", new Color(0.95f, 0.88f, 0.7f));
            G("noodles", "Dan dan noodles", "Food", 11, "Springy noodles in a nutty, gently spicy sauce.", new Color(0.9f, 0.6f, 0.35f));
            G("bao", "Char siu bao", "Food", 6, "Fluffy steamed buns with sweet barbecue pork.", new Color(0.98f, 0.96f, 0.9f));
            G("springrolls", "Spring rolls", "Food", 7, "Crisp and golden, with sweet chili dip.", new Color(0.88f, 0.65f, 0.3f));
            G("fortune", "Fortune cookie", "Food", 2, "What will it say?", new Color(0.95f, 0.78f, 0.45f));
            G("jasmine", "Jasmine tea", "Food", 4, "A little pot of fragrant jasmine tea.", new Color(0.78f, 0.82f, 0.55f));
            // garden
            G("seeds_sweetpea", "Sweet pea seeds", "Seeds", 8, "Fragrant climbing flowers. Ready in 3 days.", new Color(0.8f, 0.5f, 0.75f));
            G("seeds_lettuce", "Lettuce seeds", "Seeds", 6, "Crisp butter lettuce. Ready in 3 days.", new Color(0.5f, 0.75f, 0.4f));
            G("seeds_tomato", "Tomato seeds", "Seeds", 10, "Sun-sweet cherry tomatoes. Ready in 5 days.", new Color(0.85f, 0.3f, 0.25f));
            G("seeds_dahlia", "Dahlia tubers", "Seeds", 16, "Show-stopping blooms. Ready in 6 days.", new Color(0.9f, 0.45f, 0.35f));
            G("sweetpea", "Sweet peas", "Harvest", 14, "A fragrant bunch.", new Color(0.85f, 0.55f, 0.8f));
            G("lettuce", "Butter lettuce", "Harvest", 10, "Fresh from your garden.", new Color(0.55f, 0.8f, 0.45f));
            G("tomato", "Cherry tomatoes", "Harvest", 16, "A punnet of sweet tomatoes.", new Color(0.88f, 0.3f, 0.25f));
            G("dahlia", "Dahlias", "Harvest", 28, "Big, bright and cheerful.", new Color(0.92f, 0.45f, 0.4f));
            G("bouquet", "Bouquet", "Flowers", 30, "Arranged at Seaside Florist.", new Color(0.9f, 0.6f, 0.7f));
            // fish (sold at the fish market)
            G("fish_herring", "Pacific herring", "Fish", 0, "Small and silver.", new Color(0.7f, 0.75f, 0.8f), 12);
            G("fish_rockfish", "Copper rockfish", "Fish", 0, "Spiny, coppery, delicious.", new Color(0.8f, 0.5f, 0.35f), 26);
            G("fish_sole", "Rock sole", "Fish", 0, "Flat and well camouflaged.", new Color(0.6f, 0.55f, 0.45f), 22);
            G("fish_salmon", "Pink salmon", "Fish", 0, "A lucky catch off the pier!", new Color(0.85f, 0.55f, 0.5f), 48);
            G("fish_lingcod", "Lingcod", "Fish", 0, "A big one. Hal would be proud.", new Color(0.5f, 0.55f, 0.45f), 60);
            G("crab", "Dungeness crab", "Fish", 0, "Check its size before you keep it!", new Color(0.75f, 0.45f, 0.3f), 40);
            // quests
            G("quilt", "Finished quilt", "Quilts", 0, "Made with love at your sewing table.", new Color(0.85f, 0.6f, 0.55f), 120);
            G("letter", "Letter", "Post", 0, "Bea asked you to deliver this.", new Color(0.95f, 0.93f, 0.85f));
            G("thimble", "Silver thimble", "Treasure", 0, "Maggie's lost thimbles, scattered around town.", new Color(0.8f, 0.8f, 0.82f));
        }

        public static IEnumerable<SidItem> Shop(string fn)
        {
            switch (fn)
            {
                case "supplies": return new[] { "fabric_cream", "fabric_rose", "fabric_sea", "fabric_navy", "fabric_mustard", "fabric_sage", "fabric_berry", "fabric_sky", "thread", "batting" }.Select(Get);
                case "cafe": return new[] { "coffee", "tea", "scone", "bread" }.Select(Get);
                case "flowers": return new[] { "seeds_sweetpea", "seeds_lettuce", "seeds_tomato", "seeds_dahlia", "furn_vase_flowers", "furn_plant_small", "furn_plant_tall" }.Select(Get).Where(x => x != null);
                case "market": return new[] { "apples", "carrots", "strawberries", "eggs", "milk", "cheese", "bread", "seeds_lettuce", "seeds_tomato" }.Select(Get);
                case "chinese": return new[] { "dumplings", "noodles", "bao", "springrolls", "fortune", "jasmine" }.Select(Get);
                case "furniture": return Items.Values.Where(i => i.furniture && i.price > 0 && i.category != "Plants");
                case "books": return Items.Values.Where(i => i.furniture && (i.category == "Decor" || i.id == "furn_bookshelf" || i.id == "furn_lantern"));
                default: return Enumerable.Empty<SidItem>();
            }
        }
    }
}
