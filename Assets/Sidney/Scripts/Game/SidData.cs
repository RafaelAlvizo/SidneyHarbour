using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    [Serializable] public class SidStock { public string id; public int count; }
    /// <summary>One piece of placed furniture.  Update 2.0 stores it in the home's interior frame
    /// (lx/ly/lz/lyaw, see SidHomeContext) so a house can be rebuilt anywhere; x/y/z/yaw are the
    /// world pose kept for version-2 saves and for systems that read them directly.</summary>
    [Serializable] public class SidPlaced
    {
        public string uid, item; public float x, y, z, yaw;
        public bool local;                 // lx..lyaw are valid (schema >= 3)
        public float lx, ly, lz, lyaw;
        public string variant = "", mount = "";   // optional colour/variant id; "floor" | "wall" | "surface" | "rug"
        public Vector3 Pos => new Vector3(x, y, z);
        public Vector3 LocalPos => new Vector3(lx, ly, lz);
    }
    /// <summary>A claimed housing plot and the house standing on it (Update 2.0).</summary>
    [Serializable] public class SidHouse
    {
        public string plotId = "", type = "";
        public float x, y, z, yaw;         // world pose of the house the moment it was placed
        public int claimedDay;
        public bool seeded;                 // starter furniture already copied into items
        public int interior;                // SidHouseInterior.Version the items were placed in (0 = the first 9.6 × 8.4 m template)
        public string layout = "";          // the interior plan the items are arranged for (SidPlotInterior.kind; "" = the cottage plan)
        public List<SidPlaced> items = new List<SidPlaced>();
        public Color wallTint = Color.white, floorTint = Color.white;
        public SidHousePolicy security = new SidHousePolicy();
        public SidGardenData garden = new SidGardenData();      // the house's one garden (both its views: SidHomeGarden)
    }
    [Serializable] public class SidFriend { public string id; public int points; public int lastTalk = -1, lastGift = -1; public bool met; public int Hearts => Mathf.Clamp(points / 100, 0, 10); }
    [Serializable] public class SidQuest { public string id; public int stage; public bool done; public string target, data; public int reward; }
    /// <summary>One of today's Town Tasks (SidTasks): how far it is, what already counted towards it, and whether it has paid.</summary>
    [Serializable] public class SidTownTask { public string id; public float progress; public bool claimed; public List<string> seen = new List<string>(); }
    /// <summary>A Town Task finished on an earlier day and not claimed yet ("bonus" for a day's bonus): its coins still wait.</summary>
    [Serializable] public class SidTownReward { public string id; public int times, coins; }

    /// <summary>One purchase (or coins sent to another player), for the ATM's recent expenses.</summary>
    [Serializable] public class SidExpense
    {
        public string what = "", where = "";
        public int amount;
        public int day;                    // the town day it was spent on
        public long at;                    // when (ms since 1970, this computer's clock)
    }
    /// <summary>Coins sent to another player whose arrival on the server isn't confirmed yet (the connection dropped
    /// mid-send).  The coins are already out of the purse: SidBankAccount checks later and gives them back if the
    /// transfer never landed.</summary>
    [Serializable] public class SidBankPending { public string id = "", to = "", toName = ""; public int amount; }
    [Serializable] public class SidPlot { public int index; public string crop = ""; public int planted = -1, watered = -1, growth; }
    /// <summary>Another online player, remembered by the id their game publishes (SidSettings.playerId) and the name
    /// they last had (shown while they are away).</summary>
    [Serializable] public class SidPlayerRef { public string id = "", name = ""; }
    /// <summary>What you have turned down for one other player (SidSocial): their voice, their chat lines, how loud
    /// they are, or blocked altogether.  Remembered by their account id (or their player id without an account).</summary>
    [Serializable] public class SidSocialMute
    {
        public string id = "", name = "";
        public bool voice, chat, blocked;
        public float volume = 1f;           // 0..2
        public bool Default => !voice && !chat && !blocked && Mathf.Abs(volume - 1f) < 0.01f;
    }

    [Serializable]
    public class SidSettings
    {
        public float music = 0.55f, sfx = 0.8f, ambience = 0.7f, voice = 0.9f, mouse = 1.0f, textScale = 1.0f;
        public bool invertY, reduceMotion, highContrast, subtitles = true, alwaysRun, showMinimap = true, cameraBob, firstPerson;
        public bool minimapNorthUp;       // false: the minimap turns with the camera; true: north stays at the top
        // ---- the pov update (additive; SidPov) ----
        // (Older saves also carry clickMove and cameraView, from when there were classic controls and five views: they are
        // ignored now.  Town Overview is never saved: the game always opens in the Follow view.)
        public float viewZoom = 1f;       // the wheel's zoom on the Follow view (SidPov.MinZoom .. MaxZoom)
        public int quality = 2;
        public bool fullscreen;
        public int fps = 60;              // frame-rate cap (30 / 60); v-sync on: no more running the GPU flat out
        public string playerName = "Alex";
        public int hero = 2;              // legacy index of the last chosen hero (2 = Alex); see modelId
        public string modelId = "hero_explorer";   // Update 2.0: the character model shown on the title screen
        // ---- online (additive) ----
        public string playerId = "";      // this copy's player id, made on first use: how friends and car permissions recognise you
        public List<SidPlayerRef> playerFriends = new List<SidPlayerRef>();   // online friends (the "Friends only" car setting)
        public bool hidePlayTogetherIntro;   // "Never Show Again" on Play Together's "How Play Together Works" page (SH-044)
        // ---- social: chat and proximity voice (additive; the voice chat volume is `voice` above) ----
        public bool voiceOn = true;       // take part in voice chat during online sessions
        public bool openMic;              // false: push-to-talk (hold V); true: talk whenever the mic hears you
        public bool micMuted;             // N: your microphone is off for everyone
        public float micGain = 1f;        // 0..2
        public float micSensitivity = 0.5f;   // open mic: 0 = only loud speech opens it .. 1 = whispers do
        public string micDevice = "";     // "" = the system's default microphone
        public float voiceRange = 24f;    // when you host: how far voices carry (m)
        public List<SidSocialMute> socialMutes = new List<SidSocialMute>();
        // ---- the Harbour Office (additive) ----
        public bool radioOn = true;       // hear the town-wide harbour radio (SidRadio); scaled by `music` above

        /// <summary>This copy's player id, made and saved the first time it is needed.</summary>
        public string PlayerId
        {
            get
            {
                if (string.IsNullOrEmpty(playerId)) { playerId = Guid.NewGuid().ToString("N"); SidSave.SaveSettings(); }
                return playerId;
            }
        }
        public bool IsFriend(string id) => !string.IsNullOrEmpty(id) && playerFriends != null && playerFriends.Exists(f => f.id == id);
    }

    [Serializable]
    public class SidLook
    {
        public int hair = 0, skin = 1;
        public int hero = 2;              // stable save indices: 0 Leo, 1 Mia, 2 Alex (legacy; see modelId)
        public string modelId = "";       // the worn model: a player's own character key (SidAppearance, "av2/...") or a catalog id ("" = hero_explorer)
        // ---- character creation (additive) ----
        public bool created;              // the player finished character creation (or the save predates it: see SidAppearance.Migrate)
        public int appearanceVersion;     // 0 = saved before character creation existed; 1 = outfits and wigs (av1); 2 = characters (av2)
        public string legacyModel = "";   // the catalog look an older save wore, kept so its player can go back to it
        public Color hairColor = new Color(0.37f, 0.23f, 0.15f), top = new Color(0.9f, 0.87f, 0.81f), bottom = new Color(0.24f, 0.3f, 0.39f), shoes = new Color(0.42f, 0.29f, 0.2f);
    }

    /// <summary>A resident's permanent lot assignment. "existing" restores the authored house.</summary>
    [Serializable] public class SidNeighbor
    {
        public string plotId = "", type = "", ownerId = "";
    }

    /// <summary>The whole save game.</summary>
    [Serializable]
    public class SidState
    {
        public int version = 2;
        public int coins = SidEconomy.NewGameCoins, day = 1;
        public int daysInSidney;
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
        // ---- Update 2.0 (additive: `version` stays 2 so older builds and this one read each other) ----
        public int schema;                // 0 = pre-update save (world-space furniture), 3 = Update 2.0 (set by NewGame / Migrate)
        public string visitingHouseDesign;
        public List<string> ownedHouseDesigns = new List<string>();
        // Furnishings travel with a multiplayer-first player before they claim their solo address.
        public SidHouse unplacedHome;
        public List<SidHouse> houses = new List<SidHouse>();   // claimed plots (at most one today)
        public string activeHome = "cottage";                  // "cottage" or a SidHouse.plotId
        // Additive: absent fields keep existing adventures in their original housing flow.
        public int neighborhoodVersion;
        public bool neighborhoodPopulated;
        public List<SidNeighbor> neighbors = new List<SidNeighbor>();
        // Boat driving (additive; old saves read as locked): unlocked by finishing a chat with Hal the fisherman.  The boat is
        // moored at the wharf; it stays where it is left while the game runs and is back at the wharf in every new game.
        public bool boatDriving;
        // Online visits (additive): this save's own day, time and weather while its player follows another town's clock
        // (SidNetPlayerClock); homeDay 0 = at home.
        public int homeDay; public float homeMinutes; public int homeWeather;
        // House chores (additive): today's chore board (picked per player and town day) and a washer left running.
        public int choreDay;
        public List<string> choreList = new List<string>(), choreDone = new List<string>();
        public SidChoreLaundry choreLaundry = new SidChoreLaundry();
        public int choreCoins;              // coins today's chores have paid so far (SH-068; back to 0 with a new list)
        public int choreCoinsTotal;         // every coin chores ever paid
        public int homeTaskDay;             // SH-068: home activities paid today (tea, washing up at the sink: SidHomeTasks)
        public List<string> homeTasksDone = new List<string>();
        // Town Tasks (SH-073, SidTasks; additive): today's list with its progress, its bonus, the rewards of earlier days that
        // were never claimed (they wait for the player), and the task the HUD's Quest button names.
        public int townTaskDay;
        public List<SidTownTask> townTasks = new List<SidTownTask>();
        public bool townBonusClaimed;
        public List<SidTownReward> townRewards = new List<SidTownReward>();
        public string questTracked;
        public long choreWifiUtc;           // SH-068: a router left starting up (ChoreWifi): when it was switched on, real time (0 = none)
        public int choreWifiPort;
        // The bank (additive): the last purchases (newest first, at most SidBankAccount.ExpenseLimit), the daily bank bonus
        // run (days collected in the current five-day run; the calendar day it was last collected, days since 1970, 0 =
        // never) and transfers still being confirmed.
        public List<SidExpense> expenses = new List<SidExpense>();
        public int bankStreak, bankLastDay;
        public List<SidBankPending> bankPending = new List<SidBankPending>();
        // Jobs (additive): completed tasks and the coins they earned, for the phone's Jobs page (SidJobs).
        public int jobRides, jobDeliveries, jobCheckouts, jobEarned;
        // Mystery Club (additive, SidMystery): this player's copy of the team on a case (JSON, so a dropped or restarted town
        // can carry on), the cases solved and the badges earned (ids; the case files name them).
        public string mysteryTeam;
        public int mysteriesSolved;
        public List<string> badges = new List<string>();
        public List<string> mysteryRewarded = new List<string>();
        // Economy Consistency (additive): the coin economy this save is on (SidEconomy.Version; 0 = before the rescale, whose
        // coins SidEconomy.Migrate multiplies once).
        public int economy;
        // SH-088 (additive): the furniture reset this save has had (SidHomeReset.Version; 0 = a save from before it, whose
        // houses and furniture bag are emptied once, down to the bed, wardrobe, TV and chore board every house comes with).
        public int homeReset;

        public int Count(string id) => inventory.Find(s => s.id == id)?.count ?? 0;
        public void Add(string id, int n)
        {
            var s = inventory.Find(x => x.id == id);
            if (s == null) { s = new SidStock { id = id }; inventory.Add(s); }
            s.count = Mathf.Clamp(s.count + n, 0, 999);
            if (s.count == 0) inventory.Remove(s);
        }
        /// <summary>Pay <paramref name="c"/> coins (false when the purse is short).  <paramref name="what"/> and
        /// <paramref name="where"/> name the purchase in the ATM's recent expenses.</summary>
        public bool Spend(int c, string what, string where)
        {
            if (coins < c) return false;
            coins -= c;
            if (c > 0)
            {
                if (expenses == null) expenses = new List<SidExpense>();
                expenses.Insert(0, new SidExpense { what = what ?? "", where = where ?? "", amount = c, day = day, at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
                if (expenses.Count > SidBankAccount.ExpenseLimit) expenses.RemoveRange(SidBankAccount.ExpenseLimit, expenses.Count - SidBankAccount.ExpenseLimit);
            }
            return true;
        }
        /// <summary>Give back coins from a purchase that didn't go through (it leaves the recent expenses again).</summary>
        public void Refund(int c, string what = null)
        {
            if (c <= 0) return;
            coins += c;
            int i = expenses != null ? expenses.FindIndex(e => e != null && e.amount == c && (what == null || e.what == what)) : -1;
            if (i >= 0) expenses.RemoveAt(i);
        }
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
                if (!SidWorld.UsesSidneyTime) mm -= mm % 10;
                return string.Format("{0}:{1:00} {2}", h % 12 == 0 ? 12 : h % 12, mm, h < 12 ? "am" : "pm");
            }
        }
        public string DayName => new[] { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" }[(day - 1) % 7];
        public string Season => new[] { "Spring", "Summer", "Autumn", "Winter" }[((day - 1) / 28) % 4];
        public int DayOfSeason => (day - 1) % 28 + 1;
        public string TownDate => SidWorld.CalendarDate(day) ?? (DayName + " · " + Season.ToLowerInvariant() + " " + DayOfSeason);
        public int DaysInSidney => daysInSidney > 0 ? daysInSidney : day;
    }

    public static class SidSave
    {
        public static SidState State = new SidState();
        public static SidSettings Settings = new SidSettings();
        /// <summary>Where Reports/Sidney lives: beside the project in the editor, three levels above
        /// the player's data folder in a build (Builds/Windows/SidneyHarbor_Data).</summary>
        public static string ReportsDir => Path.GetFullPath(Application.isEditor
            ? Path.Combine(Application.dataPath, "..", "Reports", "Sidney")
            : Path.Combine(Application.dataPath, "..", "..", "..", "Reports", "Sidney"));
        /// <summary>Value after a command-line flag (null when absent).</summary>
        public static string Arg(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, flag);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        // Automated tours must never replace the player's save or accessibility settings.
        public static string Dir
        {
            get
            {
#if SIDNEY_RELEASE
                // Public release builds (Tools/release.ps1): saves live in the player's own Windows profile, never
                // beside the game, so installing, updating or reinstalling the game cannot touch them.
                return releaseDir ??= ReleaseDir();
#else
                return DevDir;
#endif
            }
        }
#if SIDNEY_RELEASE
        static string releaseDir;
        static string ReleaseDir()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sidney Harbour");
            if (Directory.Exists(dir)) return dir;
            Directory.CreateDirectory(dir);
            try
            {
                // First launch: bring along an earlier portable copy's progress (UserData beside the game), or the
                // two files from before that.  Nothing is moved or deleted, and nothing existing is overwritten.
                string portable = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "UserData"));
                if (Directory.Exists(portable)) CopyTree(portable, dir);
                else foreach (string file in new[] { "sidney_save.json", "sidney_settings.json" })
                {
                    string legacy = Path.Combine(Application.persistentDataPath, file);
                    if (File.Exists(legacy)) File.Copy(legacy, Path.Combine(dir, file), false);
                }
            }
            catch (Exception e) { Debug.LogWarning("Could not bring earlier saves along: " + e.Message); }
            return dir;
        }
        static void CopyTree(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string f in Directory.GetFiles(from)) { string t = Path.Combine(to, Path.GetFileName(f)); if (!File.Exists(t)) File.Copy(f, t, false); }
            foreach (string d in Directory.GetDirectories(from)) CopyTree(d, Path.Combine(to, Path.GetFileName(d)));
        }
#endif
        static string DevDir
        {
            get
            {
                var args = Environment.GetCommandLineArgs();
                string custom = Arg("-sidneySaveDir");
                if (!string.IsNullOrEmpty(custom)) { Directory.CreateDirectory(custom); return Path.GetFullPath(custom); }
                bool importedHeroAudit = args.Contains("-sidneyImportedHeroAudit");
                bool expansionAudit = args.Contains("-sidneyExpansionAudit");
                bool qualityAudit = args.Contains("-sidneyQualityAudit");
                bool update2 = args.Contains("-sidneyUpdate2Test");
                if (args.Contains("-sidneyNeighborhoodAudit"))
                {
                    string isolated = Path.Combine(ReportsDir, "TownOverhaul", "housing", "TestSave");
                    Directory.CreateDirectory(isolated); return isolated;
                }
                if (update2)
                {
                    string u = Path.Combine(ReportsDir, "Update2Audit", "TestSave");
                    Directory.CreateDirectory(u);
                    return u;
                }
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
                string path = Path.GetFullPath(Path.Combine(ReportsDir, expansionAudit ? "ExpansionAudit/TestSave" : importedHeroAudit ? "ImportedHeroAudit/TestSave" : qualityAudit ? "QualityPass/TestSave" : "TestSave"));
                Directory.CreateDirectory(path);
                return path;
            }
        }
        /// <summary>Player accounts: the signed-in account (Firebase uid) whose own folder, Dir/accounts/&lt;uid&gt;, holds
        /// the save game.  Null = Dir itself (automated runs, and the save from before accounts, which an account can
        /// adopt).  Settings stay in Dir: they belong to the computer, not the account.</summary>
        public static string AccountId;
        static string SaveDir
        {
            get
            {
                string d = Dir;
                if (string.IsNullOrEmpty(AccountId)) return d;
                string a = Path.Combine(d, "accounts", AccountId);
                Directory.CreateDirectory(a);
                return a;
            }
        }
        static string SavePath => Path.Combine(SaveDir, "sidney_save.json");
        static string SettingsPath => Path.Combine(Dir, "sidney_settings.json");
        public static bool HasSave => File.Exists(SavePath);
        /// <summary>Checks: where the save is written (to stand in an older account's file).</summary>
        internal static string SavePathForChecks => SavePath;
        /// <summary>The account's save, read only to describe it (the title's Play window; null when it can't be read).</summary>
        public static SidState PeekSave()
        {
            try { return File.Exists(SavePath) ? Read(SavePath) : null; } catch { return null; }
        }
        static string LegacySavePath => Path.Combine(Dir, "sidney_save.json");
        /// <summary>A town saved before accounts (in Dir itself) that the signed-in account could make its own.</summary>
        public static bool HasLegacySave => !string.IsNullOrEmpty(AccountId) && File.Exists(LegacySavePath);
        /// <summary>The pre-account save, read only to describe it (null when it can't be read).</summary>
        public static SidState PeekLegacySave()
        {
            try { return File.Exists(LegacySavePath) ? Read(LegacySavePath) : null; } catch { return null; }
        }
        /// <summary>Move the pre-account save (and its backup) into the signed-in account's folder.  Never overwrites
        /// a save the account already has.</summary>
        public static bool AdoptLegacySave()
        {
            if (!HasLegacySave || HasSave) return false;
            try
            {
                string to = SaveDir;
                foreach (var name in new[] { "sidney_save.json", "sidney_save.json.bak" })
                {
                    string from = Path.Combine(Dir, name);
                    if (File.Exists(from)) File.Move(from, Path.Combine(to, name));
                }
                Debug.Log("save: the pre-account save now belongs to account " + AccountId);
                return true;
            }
            catch (Exception e) { Debug.LogWarning("save: could not adopt the pre-account save: " + e.Message); return false; }
        }

        public static void LoadSettings()
        {
            try { if (File.Exists(SettingsPath)) Settings = JsonUtility.FromJson<SidSettings>(File.ReadAllText(SettingsPath)) ?? new SidSettings(); }
            catch (Exception e) { Debug.LogWarning("settings: " + e.Message); Settings = new SidSettings(); }
            if (Settings.playerFriends == null) Settings.playerFriends = new List<SidPlayerRef>();
            Settings.playerFriends.RemoveAll(f => f == null || string.IsNullOrEmpty(f.id));
            if (Settings.socialMutes == null) Settings.socialMutes = new List<SidSocialMute>();
            Settings.socialMutes.RemoveAll(m => m == null || string.IsNullOrEmpty(m.id));
            if (Settings.micDevice == null) Settings.micDevice = "";
            Settings.voiceRange = Mathf.Clamp(Settings.voiceRange <= 0 ? 24f : Settings.voiceRange, SidVoice.MinRange, SidVoice.MaxRange);
            Settings.viewZoom = Mathf.Clamp(Settings.viewZoom <= 0 ? 1f : Settings.viewZoom, SidPov.MinZoom, SidPov.MaxZoom);
        }
        public static void SaveSettings()
        {
            try { File.WriteAllText(SettingsPath, JsonUtility.ToJson(Settings, true)); } catch (Exception e) { Debug.LogWarning(e.Message); }
        }
        static string BackupPath => SavePath + ".bak";
        /// <summary>Why the last Load() failed (null when it succeeded or there was no save).</summary>
        public static string LastLoadError;
        /// <summary>Run after a save is read (and after NewGame): bring older saves up to the current
        /// schema and repair anything missing.  Systems append their own steps (housing, decor...).</summary>
        public static event Action<SidState> OnMigrate;

        static SidState Read(string path)
        {
            var s = JsonUtility.FromJson<SidState>(File.ReadAllText(path));
            if (s == null) throw new Exception("empty save");
            if (s.version != 2) throw new Exception("unknown save version " + s.version);
            return s;
        }
        public static bool Load()
        {
            LastLoadError = null;
            if (!File.Exists(SavePath) && !File.Exists(BackupPath)) return false;
            foreach (var path in new[] { SavePath, BackupPath, SavePath + ".tmp" })
            {
                if (!File.Exists(path)) continue;
                try
                {
                    var s = Read(path);
                    Migrate(s);
                    State = s;
                    if (path != SavePath) Debug.LogWarning("save: recovered from " + Path.GetFileName(path) + " (" + LastLoadError + ")");
                    return true;
                }
                catch (Exception e) { LastLoadError = (LastLoadError == null ? "" : LastLoadError + "; ") + Path.GetFileName(path) + ": " + e.Message; }
            }
            Debug.LogWarning("save: could not load (" + LastLoadError + ")");
            return false;
        }
        /// <summary>Keep an unreadable save next to the new one instead of overwriting it.</summary>
        public static void QuarantineUnreadable()
        {
            try
            {
                if (!File.Exists(SavePath)) return;
                string q = Path.Combine(SaveDir, "sidney_save.unreadable-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json");
                File.Copy(SavePath, q, false);
                Debug.LogWarning("save: kept the unreadable save as " + Path.GetFileName(q));
            }
            catch (Exception e) { Debug.LogWarning("save: quarantine failed: " + e.Message); }
        }
        public static void Migrate(SidState s)
        {
            if (s.inventory == null) s.inventory = new List<SidStock>();
            if (s.home == null) s.home = new List<SidPlaced>();
            if (s.friends == null) s.friends = new List<SidFriend>();
            if (s.quests == null) s.quests = new List<SidQuest>();
            // the story and its missions were removed: drop any progress and the items that only served them
            s.quests.Clear();
            s.inventory.RemoveAll(i => i != null && (i.id == "thimble" || i.id == "letter"));
            if (s.garden == null) s.garden = new List<SidPlot>();
            if (s.flags == null) s.flags = new List<string>();
            // SH-058 job screens (coffee bar, dept checkout, library desk) are new to everyone: whatever was played
            // before (the old E-E-E till, or a test build of these screens), each one starts once more with its
            // welcome card, guided first customer and coach tips.  Runs once per save.
            if (!s.flags.Contains("jobscreens_v1"))
            {
                s.flags.RemoveAll(f => f != null && (f.StartsWith("coffeebar_") || f.StartsWith("checkout_") || f.StartsWith("libdesk_")));
                s.flags.Add("jobscreens_v1");
            }
            if (s.journal == null) s.journal = new List<string>();
            if (s.houses == null) s.houses = new List<SidHouse>();
            foreach (var h in s.houses) if (h != null) { if (h.garden == null) h.garden = new SidGardenData(); SidGardenRules.Normalize(h.garden); }
            if (s.neighbors == null) s.neighbors = new List<SidNeighbor>();
            if (s.expenses == null) s.expenses = new List<SidExpense>();
            s.expenses.RemoveAll(e => e == null || e.amount <= 0);
            if (s.expenses.Count > SidBankAccount.ExpenseLimit) s.expenses.RemoveRange(SidBankAccount.ExpenseLimit, s.expenses.Count - SidBankAccount.ExpenseLimit);
            if (s.bankPending == null) s.bankPending = new List<SidBankPending>();
            s.bankPending.RemoveAll(p => p == null || string.IsNullOrEmpty(p.id) || p.amount <= 0);
            if (s.look == null) s.look = new SidLook();
            if (s.badges == null) s.badges = new List<string>();
            if (s.mysteryRewarded == null) s.mysteryRewarded = new List<string>();
            if (string.IsNullOrEmpty(s.activeHome)) s.activeHome = "cottage";
            // furniture: drop duplicate uids (a crash between two writes could have doubled a piece)
            var seen = new HashSet<string>();
            s.home.RemoveAll(p => p == null || string.IsNullOrEmpty(p.item) || (p.uid != null && !seen.Add(p.uid)));
            foreach (var h in s.houses) if (h != null)
            {
                if (h.items == null) h.items = new List<SidPlaced>();
                if (h.security == null) h.security = new SidHousePolicy();
                h.security.Normalize();
            }
            SidEconomy.Migrate(s);
            OnMigrate?.Invoke(s);
            // SH-088, after every older step (they may still move furniture to the bag): once per save
            SidHomeReset.Apply(s);
            if (s.schema < 3) s.schema = 3;
        }
        /// <summary>Did the last Save() reach the disk?  (The customisation screen says so when it did not.)</summary>
        public static bool LastSaveOk { get; private set; } = true;
        /// <summary>Automated tests: make the next Save() fail the way a full or read-only disk would.</summary>
        public static bool TestFailNextSave;
        public static void Save()
        {
            try
            {
                if (TestFailNextSave) { TestFailNextSave = false; throw new IOException("simulated disk failure"); }
                string tmp = SavePath + ".tmp";
                File.WriteAllText(tmp, SidHouseSecurity.SaveJson(State));
                // atomic swap; the previous save becomes the backup
                if (File.Exists(SavePath)) File.Replace(tmp, SavePath, BackupPath, true);
                else File.Move(tmp, SavePath);
                LastSaveOk = true;
            }
            catch (Exception e) { LastSaveOk = false; Debug.LogError("save failed: " + e.Message); }
        }
        public static void NewGame(string name, SidLook look)
        {
            if (look == null) look = new SidLook();
            look.appearanceVersion = 1;                       // a new life: its character is made in the customisation screen
            State = new SidState { look = look, schema = 3, economy = SidEconomy.Version, homeReset = SidHomeReset.Version,
                neighborhoodVersion = SidNet.I && SidNet.I.Connected ? 0 : 1 };
            Settings.playerName = string.IsNullOrWhiteSpace(name) ? "Alex" : name.Trim();
            State.Add("fabric_cream", 1); State.Add("thread", 1); State.Add("seeds_sweetpea", 3); State.Add("seeds_lettuce", 3);
        }
    }

    [Serializable] public class SidItem
    {
        public string id, name, category, surface, desc; public int price, sell; public float[] size; public bool furniture; public Color color = Color.white;
        // ---- decorating data (furniture only; Update 2.0, from sidney_catalog.json) ----
        public string group = "misc";        // tray tab: beds, seating, tables, storage, lighting, plants, wall, rugs, kitchen_bath, misc
        public string mount = "floor";       // floor | rug | wall | surface (table tops only) | any (floor or a table top)
        public string essential = "";        // what every home keeps one of (SH-068): bed, wardrobe, tv
        public Bounds box;                   // measured model bounds in the prefab (pivot on the floor, front +z)
        public float surfaceTop;             // height of a usable top (0 = nothing can stand on it)
        public Rect surfaceRect, clutter;    // usable top and the part of it the model already fills (local x/z)
        public float wallY;                  // wall pieces: pivot height above the floor (the art's height is in the mesh)
        public string[] variants = new string[0];   // colour siblings
        public bool IsHost => surfaceTop > 0.05f;
        public bool OnFloor => mount == "floor" || mount == "any";
        public bool OnSurface => mount == "surface" || mount == "any";
    }

    /// <summary>Everything that can be owned: furniture (from sidney_catalog.json) and goods.</summary>
    public static class SidCatalog
    {
        static Dictionary<string, SidItem> items;
        public static Dictionary<string, SidItem> Items { get { if (items == null) Load(); return items; } }
        public static SidItem Get(string id) => Items.TryGetValue(id ?? "", out var i) ? i : null;
        public static string Name(string id) => Get(id)?.name ?? id;

        static void G(string id, string name, string cat, int price, string desc, Color c, int sell = -1)
            => items[id] = new SidItem { id = id, name = name, category = cat, price = price, sell = sell < 0 ? price / 2 : sell, desc = desc, color = c };

        /// <summary>Decorating fields of a catalogue entry.  Older catalogues without them still work: the
        /// box falls back to the footprint size and the mount to the legacy "surface" value.</summary>
        static void Decor(SidItem it, Dictionary<string, object> d)
        {
            float[] Arr(string k) => d.L(k)?.Select(x => x is double v ? (float)v : 0f).ToArray();
            it.group = d.S("group", "misc");
            it.mount = d.S("mount", it.surface == "wall" && it.size[1] < 0.15f ? "wall" : it.surface == "rug" ? "rug" : it.surface == "table" ? "surface" : it.surface == "any" ? "any" : "floor");
            it.essential = d.S("essential");
            var b = Arr("box");
            if (b != null && b.Length == 6) { var lo = new Vector3(b[0], b[1], b[2]); var hi = new Vector3(b[3], b[4], b[5]); it.box = new Bounds((lo + hi) / 2, hi - lo); }
            else it.box = new Bounds(new Vector3(0, 0.4f, 0), new Vector3(it.size[0], 0.8f, it.size.Length > 1 ? it.size[1] : it.size[0]));
            it.surfaceTop = d.F("surfaceTop");
            var r = Arr("surfaceRect"); if (r != null && r.Length == 4) it.surfaceRect = Rect.MinMaxRect(r[0], r[1], r[2], r[3]);
            var c = Arr("clutter"); if (c != null && c.Length == 4) it.clutter = Rect.MinMaxRect(c[0], c[1], c[2], c[3]);
            it.wallY = d.F("wallY");
            it.variants = d.L("variants")?.Select(x => x as string).Where(x => !string.IsNullOrEmpty(x)).ToArray() ?? new string[0];
        }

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
                    Decor(it, d);
                    items[it.id] = it;
                }
            }
            // fabrics (Needle & Thread)
            G("fabric_cream", "Cream calico", "Fabric", 180, "Soft unbleached cotton. Goes with everything.", new Color(0.93f, 0.89f, 0.8f));
            G("fabric_rose", "Rose garden print", "Fabric", 220, "Faded pink roses on ivory.", new Color(0.86f, 0.55f, 0.56f));
            G("fabric_sea", "Sea-glass cotton", "Fabric", 220, "The green-blue of the Haro Strait in June.", new Color(0.52f, 0.73f, 0.7f));
            G("fabric_navy", "Harbour navy", "Fabric", 200, "Deep navy twill, like the marina at dusk.", new Color(0.2f, 0.27f, 0.39f));
            G("fabric_mustard", "Mustard flannel", "Fabric", 240, "Warm and cosy, for autumn quilts.", new Color(0.8f, 0.6f, 0.23f));
            G("fabric_sage", "Sage linen", "Fabric", 260, "Quiet, earthy, a little bit fancy.", new Color(0.62f, 0.7f, 0.6f));
            G("fabric_berry", "Berry gingham", "Fabric", 220, "Picnic-blanket checks.", new Color(0.62f, 0.25f, 0.33f));
            G("fabric_sky", "Sky chambray", "Fabric", 200, "Light, airy, a summer staple.", new Color(0.62f, 0.75f, 0.86f));
            G("thread", "Spool of thread", "Notions", 60, "Strong cotton thread. One quilt needs one spool.", new Color(0.9f, 0.85f, 0.75f));
            G("batting", "Wool batting", "Notions", 140, "The warm middle layer of a quilt.", new Color(0.96f, 0.95f, 0.9f));
            // food & drink
            G("coffee", "Cup of coffee", "Food", 50, "From Morning Tide. Smells wonderful.", new Color(0.45f, 0.3f, 0.2f));
            G("scone", "Blueberry scone", "Food", 40, "A famous local scone.", new Color(0.85f, 0.68f, 0.45f));
            G("bread", "Sourdough loaf", "Food", 70, "Crusty, still warm.", new Color(0.8f, 0.6f, 0.35f));
            G("picnic", "Picnic basket", "Food", 0, "Sandwiches, scones and lemonade for a sunny afternoon.", new Color(0.75f, 0.6f, 0.4f), 300);
            G("tea", "London fog", "Food", 50, "Earl Grey latte with vanilla.", new Color(0.7f, 0.6f, 0.5f));
            // fresh market produce
            G("apples", "Bag of apples", "Food", 60, "Crunchy Saanich apples.", new Color(0.86f, 0.3f, 0.28f));
            G("carrots", "Bunch of carrots", "Food", 40, "Sweet, with their green tops on.", new Color(0.95f, 0.55f, 0.2f));
            G("eggs", "Free-range eggs", "Food", 70, "A half dozen from a farm up the peninsula.", new Color(0.95f, 0.9f, 0.8f));
            G("cheese", "Island cheddar", "Food", 120, "Aged, crumbly and sharp.", new Color(0.98f, 0.82f, 0.4f));
            G("milk", "Bottle of milk", "Food", 50, "In a proper glass bottle.", new Color(0.97f, 0.97f, 0.95f));
            G("strawberries", "Strawberries", "Food", 90, "A punnet, still warm from the sun.", new Color(0.9f, 0.25f, 0.3f));
            // Golden Lantern (the Chinese kitchen the Restaurant & Bar replaced): kept so saved bags still know them
            G("dumplings", "Pork & chive dumplings", "Food", 90, "Six pan-fried dumplings with black vinegar.", new Color(0.95f, 0.88f, 0.7f));
            G("noodles", "Dan dan noodles", "Food", 110, "Springy noodles in a nutty, gently spicy sauce.", new Color(0.9f, 0.6f, 0.35f));
            G("bao", "Char siu bao", "Food", 60, "Fluffy steamed buns with sweet barbecue pork.", new Color(0.98f, 0.96f, 0.9f));
            G("springrolls", "Spring rolls", "Food", 70, "Crisp and golden, with sweet chili dip.", new Color(0.88f, 0.65f, 0.3f));
            G("fortune", "Fortune cookie", "Food", 20, "What will it say?", new Color(0.95f, 0.78f, 0.45f));
            G("jasmine", "Jasmine tea", "Food", 40, "A little pot of fragrant jasmine tea.", new Color(0.78f, 0.82f, 0.55f));
            // Restaurant & Bar (Beacon Avenue): the dinner menu and the bar's alcohol-free drinks
            G("chowder", "Clam chowder", "Food", 90, "Creamy, with clams from the strait and a sourdough roll.", new Color(0.95f, 0.9f, 0.78f));
            G("fishchips", "Fish & chips", "Food", 120, "Crispy battered lingcod with thick-cut chips and lemon.", new Color(0.93f, 0.75f, 0.4f));
            G("linguine", "Seafood linguine", "Food", 140, "Prawns and mussels tossed in garlic butter and herbs.", new Color(0.96f, 0.86f, 0.62f));
            G("lavacake", "Chocolate lava cake", "Food", 70, "Warm in the middle, with a scoop of vanilla.", new Color(0.4f, 0.24f, 0.16f));
            G("lemonade", "Sparkling lemonade", "Food", 40, "Fizzy and tart, with a sprig of mint.", new Color(0.98f, 0.92f, 0.55f));
            G("spritzer", "Berry spritzer", "Food", 50, "Muddled berries, soda and a twist of lime.", new Color(0.86f, 0.33f, 0.5f));
            // garden
            G("seeds_sweetpea", "Sweet pea seeds", "Seeds", 80, "Fragrant climbing flowers. Ready in 3 days.", new Color(0.8f, 0.5f, 0.75f));
            G("seeds_lettuce", "Lettuce seeds", "Seeds", 60, "Crisp butter lettuce. Ready in 3 days.", new Color(0.5f, 0.75f, 0.4f));
            G("seeds_tomato", "Tomato seeds", "Seeds", 100, "Sun-sweet cherry tomatoes. Ready in 5 days.", new Color(0.85f, 0.3f, 0.25f));
            G("seeds_dahlia", "Dahlia tubers", "Seeds", 160, "Show-stopping blooms. Ready in 6 days.", new Color(0.9f, 0.45f, 0.35f));
            G("sweetpea", "Sweet peas", "Harvest", 140, "A fragrant bunch.", new Color(0.85f, 0.55f, 0.8f));
            G("lettuce", "Butter lettuce", "Harvest", 100, "Fresh from your garden.", new Color(0.55f, 0.8f, 0.45f));
            G("tomato", "Cherry tomatoes", "Harvest", 160, "A punnet of sweet tomatoes.", new Color(0.88f, 0.3f, 0.25f));
            G("dahlia", "Dahlias", "Harvest", 280, "Big, bright and cheerful.", new Color(0.92f, 0.45f, 0.4f));
            // home gardens: more to plant, and what it gives (sold like the community garden's crops)
            G("seeds_carrot", "Carrot seeds", "Seeds", 60, "Sweet little carrots. Ready in 4 nights.", new Color(0.95f, 0.55f, 0.2f));
            G("seeds_strawberry", "Strawberry runners", "Seeds", 90, "Berries in 4 nights, then more every 2.", new Color(0.9f, 0.25f, 0.3f));
            G("seeds_sunflower", "Sunflower seeds", "Seeds", 80, "Tall and golden. Ready in 5 nights.", new Color(0.98f, 0.8f, 0.2f));
            G("bulbs_tulip", "Tulip bulbs", "Seeds", 100, "Spring cups of colour. Ready in 4 nights.", new Color(0.95f, 0.38f, 0.45f));
            G("bush_rose", "Rose bush cutting", "Seeds", 240, "Roses in 5 nights, then every 2. Keep it trimmed.", new Color(0.86f, 0.3f, 0.42f));
            G("sapling_apple", "Apple sapling", "Seeds", 400, "A fruit tree for a tree spot. Apples from night 7, then every 3.", new Color(0.86f, 0.25f, 0.22f));
            G("sapling_pear", "Pear sapling", "Seeds", 400, "A fruit tree for a tree spot. Pears from night 8, then every 3.", new Color(0.78f, 0.82f, 0.35f));
            G("garden_carrots", "Home-grown carrots", "Harvest", 120, "Pulled from your own garden.", new Color(0.95f, 0.55f, 0.2f));
            G("garden_strawberries", "Home-grown strawberries", "Harvest", 140, "Warm from the sun in your garden.", new Color(0.9f, 0.22f, 0.28f));
            G("sunflower", "Sunflowers", "Harvest", 160, "A big, cheerful armful.", new Color(0.98f, 0.8f, 0.2f));
            G("tulips", "Tulips", "Harvest", 180, "A bunch of bright tulips.", new Color(0.95f, 0.38f, 0.45f));
            G("roses", "Garden roses", "Harvest", 240, "Fragrant roses from your own bush.", new Color(0.88f, 0.3f, 0.42f));
            G("garden_apples", "Home-grown apples", "Harvest", 140, "Crisp apples from your own tree.", new Color(0.86f, 0.25f, 0.22f));
            G("pears", "Pears", "Harvest", 140, "Sweet, juicy pears from your own tree.", new Color(0.8f, 0.84f, 0.35f));
            G("bouquet", "Bouquet", "Flowers", 300, "Arranged at Seaside Florist.", new Color(0.9f, 0.6f, 0.7f));
            // fish (sold at the fish market).  Economy Consistency: these kept their values when the other prices went up
            // ten times: a catch takes about 18 s, so a five-minute session already pays about SidEconomy.CoinsPerMinute.
            G("fish_herring", "Pacific herring", "Fish", 0, "Small and silver.", new Color(0.7f, 0.75f, 0.8f), 12);
            G("fish_rockfish", "Copper rockfish", "Fish", 0, "Spiny, coppery, delicious.", new Color(0.8f, 0.5f, 0.35f), 26);
            G("fish_sole", "Rock sole", "Fish", 0, "Flat and well camouflaged.", new Color(0.6f, 0.55f, 0.45f), 22);
            G("fish_salmon", "Pink salmon", "Fish", 0, "A lucky catch off the pier!", new Color(0.85f, 0.55f, 0.5f), 48);
            G("fish_lingcod", "Lingcod", "Fish", 0, "A big one.", new Color(0.5f, 0.55f, 0.45f), 60);
            G("butterfly", "Harbour butterfly", "Nature", 0, "A flutter of colour from the park.", new Color(.3f, .7f, .9f), 0);
            G("crab", "Dungeness crab", "Fish", 0, "Check its size before you keep it!", new Color(0.75f, 0.45f, 0.3f), 40);
            // quests
            G("quilt", "Finished quilt", "Quilts", 0, "Made with love at your sewing table.", new Color(0.85f, 0.6f, 0.55f), 1200);
            G("letter", "Letter", "Post", 0, "A sealed letter.", new Color(0.95f, 0.93f, 0.85f));
            G("thimble", "Silver thimble", "Treasure", 0, "A silver thimble.", new Color(0.8f, 0.8f, 0.82f));
            // the department store's items (furniture you can place; sold only by the store, at the Harbour Office's prices)
            SidDeptItems.AddToCatalog(items);
            // the planters you lay out a home garden with (decorate mode, in a garden)
            SidGardenRules.AddToCatalog(items);
            // the classic TV every home has, and the roles a home keeps (bed, wardrobe, TV: SH-068)
            SidHomeEssentials.AddToCatalog(items);
        }

        public static IEnumerable<SidItem> Shop(string fn)
        {
            switch (fn)
            {
                case "supplies": return new[] { "fabric_cream", "fabric_rose", "fabric_sea", "fabric_navy", "fabric_mustard", "fabric_sage", "fabric_berry", "fabric_sky", "thread", "batting" }.Select(Get);
                case "cafe": return new[] { "coffee", "tea", "scone", "bread" }.Select(Get);
                case "flowers": return new[] { "seeds_sweetpea", "seeds_lettuce", "seeds_tomato", "seeds_dahlia", "seeds_sunflower", "bulbs_tulip", "bush_rose", "furn_vase_flowers", "furn_plant_small", "furn_plant_tall" }.Select(Get).Where(x => x != null);
                case "market": return new[] { "apples", "carrots", "strawberries", "lettuce", "tomato", "eggs", "milk", "cheese", "bread", "seeds_lettuce", "seeds_tomato", "seeds_carrot", "seeds_strawberry", "sapling_apple", "sapling_pear" }.Select(Get);
                case "restaurant": return new[] { "chowder", "fishchips", "linguine", "lavacake", "lemonade", "spritzer" }.Select(Get);
                case "furniture": return Items.Values.Where(i => i.furniture && i.price > 0 && i.category != "Plants");
                case "books": return Items.Values.Where(i => i.furniture && (i.category == "Decor" || i.id == "furn_bookshelf" || i.id == "furn_lantern"));
                default: return Enumerable.Empty<SidItem>();
            }
        }
    }
}
