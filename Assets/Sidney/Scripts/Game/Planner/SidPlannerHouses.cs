using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Town Planner: houses and their prices (F6, or `dev houses`).  Every house type players can build, with
    /// two views each: the exterior on the showroom's grey stage, and the interior (the plot's room below the town,
    /// with the decorate mode's dollhouse cut-away).  Its price in coins, or free, is edited here and applied to this
    /// dev session at once (the lot chooser uses it).  The prices alone are exported as a small JSON file meant to be
    /// pasted into an AI chat, read back (file or clipboard), and on request written into sidney_plots.json types[].
    /// Nothing else in Assets is ever written.</summary>
    public sealed partial class SidPlanner
    {
        public const string HousesSchema = "sidney-house-prices";
        public const int HousesSchemaVersion = 1;
        public const string HousesTestFlag = "-sidneyPlannerHousesTest";
        public const string HouseDataRel = "Assets/Sidney/Resources/sidney_plots.json";
        public static string HousesDir { get { var d = Path.Combine(SidPlannerIO.Folder, "Houses"); Directory.CreateDirectory(d); return d; } }
        public static string HousesFile => Path.Combine(HousesDir, "house-prices.json");
        /// <summary>The project's data file (the dev build runs from the project's Builds/Windows).</summary>
        public static string HouseDataFile => Path.GetFullPath(Path.Combine(SidSave.ReportsDir, "..", "..", HouseDataRel));

        public sealed class HouseRow
        {
            public SidHouseType type;
            public int origPrice; public bool origFree;      // the game data when dev mode started (or when last written)
            public string note = "";
            public ShowAsset asset;
            public bool Changed => type.price != origPrice || type.free != origFree;
        }
        public List<HouseRow> HouseRows { get; private set; } = new List<HouseRow>();
        public int HouseIndex { get; private set; }
        public bool HouseInterior { get; private set; }
        public HouseRow SelectedHouse => HouseIndex >= 0 && HouseIndex < HouseRows.Count ? HouseRows[HouseIndex] : null;
        /// <summary>The plot whose room the interior view shows (null outside the interior view).</summary>
        public SidHousePlot HouseInteriorPlot { get; private set; }
        public string HousesMessage { get; private set; } = "";
        bool housesMessageBad;
        string housePriceField = "", houseNoteField = ""; HouseRow fieldsFor;
        Vector2 houseListScroll, houseInspScroll, houseLeftScroll; float confirmWriteUntil;
        SidHomeContext houseCtx; SidRoom houseRoomLoaded, houseRoomPrev; bool houseRoomSwapped;
        float inYaw, inPitch = 58, inDist = 12, inHomeDist = 12; Vector3 inTarget, inHome;
        string savedShowKind;
        static int newGameCoins = -1;
        static readonly Color InteriorBg = new Color(0.16f, 0.145f, 0.135f);

        void HouseMsg(string s, bool bad) { HousesMessage = s; housesMessageBad = bad; Status(s, 6); Debug.Log("TOWN_PLANNER houses: " + s); }
        static string Rel(string path)
        {
            try { var root = Path.GetFullPath(Path.Combine(SidSave.ReportsDir, "..", "..")) + Path.DirectorySeparatorChar; var f = Path.GetFullPath(path); return f.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? f.Substring(root.Length).Replace('\\', '/') : f; }
            catch { return path; }
        }
        public static int NewGameCoins { get { if (newGameCoins < 0) newGameCoins = new SidState().coins; return newGameCoins; } }

        // ================================================================== rows
        void BuildHouseRows()
        {
            var keep = new Dictionary<SidHouseType, HouseRow>();
            foreach (var r in HouseRows) if (r.type != null) keep[r.type] = r;
            var list = new List<HouseRow>();
            var hs = SidHousing.I;
            if (hs) foreach (var t in hs.types)
                    if (t != null && !string.IsNullOrEmpty(t.id)) list.Add(keep.TryGetValue(t, out var r) ? r : new HouseRow { type = t, origPrice = t.price, origFree = t.free });
            HouseRows = list;
            HouseIndex = Mathf.Clamp(HouseIndex, 0, Mathf.Max(0, list.Count - 1));
        }

        public HouseRow HouseRowOf(string id) => HouseRows.FirstOrDefault(r => r.type.id == id);
        static string HouseName(SidHouseType t) => string.IsNullOrEmpty(t.label) ? t.id : t.label;
        /// <summary>Lots this house can stand on (the installer's list, and it fits).</summary>
        public static int LotsFor(SidHouseType t) { var hs = SidHousing.I; return hs ? hs.plots.Count(p => p != null && p.types.Contains(t.id) && p.Fits(t)) : 0; }
        /// <summary>A first home on a lot that offers every house: the welcome deed makes the cheapest one free and the
        /// others cost the difference to it (SidHousing.CostFor).</summary>
        public int FirstHomeCost(SidHouseType t)
        {
            int cheapest = HouseRows.Count == 0 ? 0 : HouseRows.Min(r => r.type.Cost);
            return Mathf.Max(0, t.Cost - cheapest);
        }

        // ================================================================== enter / leave
        public void EnterHouses()
        {
            if (!Ready || CurrentView == View.Houses) return;
            if (CurrentView != View.Fly && CurrentView != View.Top) EnterPlanning(View.Fly);
            if (photoMode) SetPhotoMode(false);
            BuildHouseRows();
            savedShowKind = showKind;
            CurrentView = View.Houses;
            if (SidGame.I && SidGame.I.Mode == SidGame.GameMode.Play) SidGame.I.SetMode(SidGame.GameMode.Cutscene);
            if (SidCamera.I) SidCamera.I.enabled = false;
            if (SidUI.Root) SidUI.Root.enabled = false;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            if (!envSaved && cam)
            {
                savedClear = cam.clearFlags; savedBg = cam.backgroundColor; savedFar = cam.farClipPlane; savedFog = RenderSettings.fog; savedHour = SidSave.State.Hours;
                envSaved = true;
            }
            SetHour(13);
            BuildStage();
            if (HouseRows.Count == 0) { HouseMsg("This build has no house types (the housing install is missing).", true); return; }
            ShowHouse(HouseIndex, HouseInterior);
            Status("Houses: pick a house on the left. Tab switches exterior / interior. F6 or Esc goes back to town.", 6);
        }

        void ExitHouses()
        {
            LeaveInterior();
            ExitShowroom();                 // the stage and the camera / sky settings
            ShowSelected = null; showKind = savedShowKind ?? KindTown; showKey = null;
        }

        /// <summary>Show house `index` (wraps), from outside or inside.</summary>
        public void ShowHouse(int index, bool interior)
        {
            if (HouseRows.Count == 0) { HouseInterior = false; return; }
            HouseIndex = ((index % HouseRows.Count) + HouseRows.Count) % HouseRows.Count;
            RefreshHouseFields();
            if (interior && EnterInterior()) { HouseInterior = true; return; }
            HouseInterior = false;
            LeaveInterior();
            var row = SelectedHouse;
            if (row.asset == null) row.asset = HouseAsset(row.type);
            if (ShowSelected != row.asset || stage.Count != 1 || stage[0].asset != row.asset) ShowSelect(row.asset, false); else FrameStage();
            showYaw = 145; showPitch = 12; spin = 0; Turntable = false;      // the front (+z) three-quarters on
        }

        static ShowAsset HouseAsset(SidHouseType t) => new ShowAsset
        {
            id = "house/" + t.id, kind = KindHouse, name = HouseName(t), prefabName = t.prefab ? t.prefab.name : "", prefab = t.prefab, house = t,
            sourceFile = HouseDataRel, sourceRef = "types[id=" + t.id + "]", detail = t.dims ?? "",
        };

        /// <summary>The room the interior view shows: the dev-mode home when there is one (it has the starter
        /// furniture), else the first plot's empty room.  Every house type uses the same interior template.</summary>
        static SidHousePlot PickInteriorPlot()
        {
            var hs = SidHousing.I; if (!hs) return null;
            var mine = hs.Mine?.plot;
            if (mine != null && mine.room && mine.frame) return mine;
            return hs.plots.Where(p => p != null && p.room && p.frame).OrderBy(p => p.id, StringComparer.Ordinal).FirstOrDefault();
        }

        bool EnterInterior()
        {
            var plot = PickInteriorPlot();
            if (plot == null) { HouseMsg("No house interior was found in this build (the housing install made none).", true); return false; }
            bool fresh = HouseInteriorPlot != plot || houseCtx == null;
            if (HouseInteriorPlot != null && HouseInteriorPlot != plot) LeaveInterior();
            HouseInteriorPlot = plot;
            var layout = plot.frame.GetComponent<SidInteriorLayout>();
            houseCtx = SidHomes.Get(plot.id);
            if (houseCtx == null || houseCtx.frame != plot.frame || !houseCtx.layout)
                houseCtx = new SidHomeContext { id = plot.id, label = plot.label, frame = plot.frame, layout = layout, room = plot.room };
            if (plot.room && !plot.room.gameObject.activeSelf) { plot.room.Load(); houseRoomLoaded = plot.room; }
            if (!houseRoomSwapped) { houseRoomPrev = SidRoom.Current; houseRoomSwapped = true; }
            SidRoom.Current = plot.room;            // the weather lights it as an interior
            if (fresh)
            {
                var size = layout ? layout.size : new Vector2(10.8f, 9.6f);
                inHome = plot.frame.position + Vector3.up * 0.8f;           // the frame: floor level, middle of the interior
                inHomeDist = Mathf.Max(size.x, size.y) * 0.6f / Mathf.Tan(camFov * 0.5f * Mathf.Deg2Rad) * 1.05f;
                FrameInterior();
            }
            return true;
        }

        void FrameInterior()
        {
            inTarget = inHome; inDist = inHomeDist; inPitch = 58;
            inYaw = (HouseInteriorPlot != null ? HouseInteriorPlot.frame.eulerAngles.y : 0) + 25;   // from the front door side, a little to the left
        }

        void LeaveInterior()
        {
            if (houseCtx != null) SidDecorCutaway.Restore();
            if (houseRoomLoaded && houseRoomLoaded != houseRoomPrev) houseRoomLoaded.Unload();
            houseRoomLoaded = null;
            if (houseRoomSwapped) { SidRoom.Current = houseRoomPrev; houseRoomSwapped = false; houseRoomPrev = null; }
            houseCtx = null; HouseInteriorPlot = null;
        }

        public void FrameHouse() { if (HouseInterior) FrameInterior(); else FrameStage(); }

        // ================================================================== per-frame
        void HousesUpdate(bool typing)
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (Turntable && !HouseInterior) spin = (spin + dt * 20f) % 360f;
            bool overUI = MouseOverUI();
            if (!typing && HouseRows.Count > 0)
            {
                bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                if (Input.GetKeyDown(KeyCode.F1)) help = !help;
                if (Input.GetKeyDown(KeyCode.Tab)) ShowHouse(HouseIndex, !HouseInterior);
                if (Input.GetKeyDown(KeyCode.Alpha1)) ShowHouse(HouseIndex, false);
                if (Input.GetKeyDown(KeyCode.Alpha2)) ShowHouse(HouseIndex, true);
                if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.PageDown)) ShowHouse(HouseIndex + 1, HouseInterior);
                if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.PageUp)) ShowHouse(HouseIndex - 1, HouseInterior);
                if (Input.GetKeyDown(KeyCode.Space) && !HouseInterior) Turntable = !Turntable;
                if (Input.GetKeyDown(KeyCode.F)) FrameHouse();
                if (ctrl && Input.GetKeyDown(KeyCode.E)) ExportHouses();
            }
            if (Input.GetMouseButtonDown(1) && !overUI) lookHeld = true;
            if (!Input.GetMouseButton(1)) lookHeld = false;
            float mx = Input.GetAxis("Mouse X"), my = Input.GetAxis("Mouse Y");
            float wheel = overUI ? 0 : Input.GetAxis("Mouse ScrollWheel");
            bool pan = Input.GetMouseButton(2) && !overUI;
            if (HouseInterior)
            {
                if (lookHeld) { inYaw += mx * 3f; inPitch = Mathf.Clamp(inPitch - my * 3f, 8, 89); }
                if (pan) { var r = Quaternion.Euler(inPitch, inYaw, 0); inTarget -= (r * Vector3.right * mx + r * Vector3.up * my) * inDist * 0.03f; }
                if (Mathf.Abs(wheel) > 0.001f) inDist = Mathf.Clamp(inDist * (wheel > 0 ? 0.88f : 1.14f), 1.2f, 40);
                return;
            }
            if (lookHeld) { showYaw += mx * 3f; showPitch = Mathf.Clamp(showPitch - my * 3f, -10, 89); }
            if (pan) { var r = Quaternion.Euler(showPitch, showYaw, 0); showTarget -= (r * Vector3.right * mx + r * Vector3.up * my) * showDist * 0.03f; }
            if (Mathf.Abs(wheel) > 0.001f) showDist = Mathf.Clamp(showDist * (wheel > 0 ? 0.88f : 1.14f), 0.8f, 400);
        }

        void HousesCamera()
        {
            if (!HouseInterior) { ShowroomCamera(); DrawStage(); return; }
            if (!cam || HouseInteriorPlot == null) return;
            cam.orthographic = false; cam.fieldOfView = camFov;
            var rot = Quaternion.Euler(inPitch, inYaw, 0);
            var p = inTarget - rot * Vector3.forward * inDist;
            cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(inTarget - p));
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = InteriorBg;
            cam.farClipPlane = 300; RenderSettings.fog = false;
            if (houseCtx != null && houseCtx.layout && houseCtx.frame) SidDecorCutaway.Apply(houseCtx, p, inTarget);
        }

        // ================================================================== editing
        public void SetHousePrice(HouseRow r, int price) { if (r == null) return; r.type.price = Mathf.Clamp(price, 0, SidHousePrices.MaxPrice); if (r == SelectedHouse) RefreshHouseFields(); }
        public void SetHouseFree(HouseRow r, bool free) { if (r != null) r.type.free = free; }
        public void ResetHouse(HouseRow r) { if (r == null) return; r.type.price = r.origPrice; r.type.free = r.origFree; if (r == SelectedHouse) RefreshHouseFields(); }
        public void ResetAllHouses() { foreach (var r in HouseRows) { r.type.price = r.origPrice; r.type.free = r.origFree; } RefreshHouseFields(); HouseMsg("Every house is back to the game data's price.", false); }

        void RefreshHouseFields()
        {
            // a focused text field keeps its own copy of the text and would write the old house's value into this one
            GUIUtility.keyboardControl = 0;
            var r = SelectedHouse; fieldsFor = r;
            housePriceField = r != null ? r.type.price.ToString(CultureInfo.InvariantCulture) : "";
            houseNoteField = r != null ? r.note ?? "" : "";
        }

        // ================================================================== export / import (houses only)
        static string Q(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c == '\n') sb.Append("\\n"); else if (c == '\r') { } else if (c == '\t') sb.Append("\\t");
                else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        /// <summary>The houses-only file: what to edit (price, free), the rules that turn a price into what a player
        /// pays, and each house with some context.  Written so an AI chat can change it and send the whole file back.</summary>
        public string HousesJson()
        {
            var inv = CultureInfo.InvariantCulture; var sb = new StringBuilder(); const string nl = "\n";
            sb.Append("{").Append(nl);
            sb.Append("  \"schema\": ").Append(Q(HousesSchema)).Append(",").Append(nl);
            sb.Append("  \"schemaVersion\": ").Append(HousesSchemaVersion).Append(",").Append(nl);
            sb.Append("  \"game\": \"Sidney Harbour\",").Append(nl);
            sb.Append("  \"exported\": ").Append(Q(DateTime.Now.ToString("yyyy-MM-dd HH:mm", inv))).Append(",").Append(nl);
            sb.Append("  \"howToEdit\": ").Append(Q("Change only \"price\" (whole coins, 0 or more) and \"free\" (true = the house costs nothing, whatever its price) of each house, and optionally its \"note\" to explain the choice. Keep every \"id\" exactly as it is, keep the JSON valid, and send back the whole file. The other fields are context and are ignored when the file is loaded back into the game.")).Append(",").Append(nl);
            sb.Append("  \"economy\": {").Append(nl);
            sb.Append("    \"currency\": \"coins\",").Append(nl);
            sb.Append("    \"newGameCoins\": ").Append(NewGameCoins).Append(",").Append(nl);
            sb.Append("    \"firstHome\": ").Append(Q("A player's first home comes with a welcome deed: the cheapest house offered on the chosen lot costs nothing and every other house costs the difference to it (firstHomeCost below assumes a lot that offers every house).")).Append(",").Append(nl);
            sb.Append("    \"moving\": ").Append(Q("Moving to another lot pays the difference to the price of the house you leave; moving to a cheaper house is free.")).Append(",").Append(nl);
            sb.Append("    \"refund\": ").Append(Q("If the lot of a player's house disappears, the player gets the house's price back.")).Append(nl);
            sb.Append("  },").Append(nl);
            sb.Append("  \"houses\": [").Append(nl);
            for (int i = 0; i < HouseRows.Count; i++)
            {
                var r = HouseRows[i]; var t = r.type;
                sb.Append("    {").Append(nl);
                sb.Append("      \"id\": ").Append(Q(t.id)).Append(",").Append(nl);
                sb.Append("      \"name\": ").Append(Q(HouseName(t))).Append(",").Append(nl);
                sb.Append("      \"price\": ").Append(t.price.ToString(inv)).Append(",").Append(nl);
                sb.Append("      \"free\": ").Append(t.free ? "true" : "false").Append(",").Append(nl);
                sb.Append("      \"note\": ").Append(Q(r.note ?? "")).Append(",").Append(nl);
                sb.Append("      \"description\": ").Append(Q(t.desc ?? "")).Append(",").Append(nl);
                sb.Append("      \"size\": ").Append(Q(t.dims ?? "")).Append(",").Append(nl);
                sb.Append("      \"footprintMetres\": ").Append(Q(t.Width.ToString("0.0", inv) + " wide x " + (t.BackDepth + t.PorchDepth).ToString("0.0", inv) + " deep with the porch")).Append(",").Append(nl);
                sb.Append("      \"model\": ").Append(Q(t.prefab ? t.prefab.name : "")).Append(",").Append(nl);
                sb.Append("      \"lotsItFits\": ").Append(LotsFor(t)).Append(",").Append(nl);
                sb.Append("      \"firstHomeCost\": ").Append(FirstHomeCost(t)).Append(nl);
                sb.Append("    }").Append(i < HouseRows.Count - 1 ? "," : "").Append(nl);
            }
            sb.Append("  ]").Append(nl).Append("}").Append(nl);
            return sb.ToString();
        }

        public bool ExportHouses(string path = null)
        {
            path = path ?? HousesFile;
            try
            {
                File.WriteAllText(path, HousesJson(), new UTF8Encoding(false));
                HouseMsg("Exported " + HouseRows.Count + " house prices to " + Rel(path) + ". Paste that file into an AI chat; bring the answer back with Load file or Paste.", false);
                return true;
            }
            catch (Exception e) { HouseMsg("The export failed: " + e.Message, true); return false; }
        }

        public void CopyHousesJson() { GUIUtility.systemCopyBuffer = HousesJson(); HouseMsg("The house prices JSON is on the clipboard: paste it into an AI chat.", false); }

        public bool LoadHousesFile(string path = null)
        {
            path = path ?? HousesFile;
            if (!File.Exists(path)) { HouseMsg("There is no " + Rel(path) + " yet: Export first, or Paste an answer from the clipboard.", true); return false; }
            try { return ImportHouses(File.ReadAllText(path), Rel(path)); }
            catch (Exception e) { HouseMsg("Could not read " + Rel(path) + ": " + e.Message, true); return false; }
        }

        public bool PasteHouses() => ImportHouses(GUIUtility.systemCopyBuffer, "the clipboard");

        /// <summary>Apply the prices in a houses file (or a chat answer that holds one) to this session, by house id.</summary>
        public bool ImportHouses(string text, string from)
        {
            var map = SidHousePrices.Read(text, "houses", out var problem);
            if (problem != null) { HouseMsg("Nothing loaded from " + from + ": " + problem + ".", true); return false; }
            var changes = new List<string>(); var unknown = new List<string>(); int matched = 0;
            foreach (var kv in map)
            {
                var r = HouseRowOf(kv.Key);
                if (r == null) { unknown.Add(kv.Key); continue; }
                matched++;
                var e = kv.Value; int op = r.type.price; bool of = r.type.free;
                if (e.hasPrice) r.type.price = e.price;
                if (e.hasFree) r.type.free = e.free;
                if (e.note != null) r.note = e.note;
                if (op != r.type.price || of != r.type.free) changes.Add(HouseName(r.type) + " " + SidHousePrices.Describe(op, of) + " -> " + SidHousePrices.Describe(r.type.price, r.type.free));
            }
            RefreshHouseFields();
            if (matched == 0) { HouseMsg("Nothing loaded from " + from + ": none of its house ids (" + string.Join(", ", unknown) + ") is a house in this game.", true); return false; }
            var missing = HouseRows.Where(r => !map.ContainsKey(r.type.id)).Select(r => r.type.id).ToList();
            var msg = "Loaded " + matched + " house(s) from " + from + ": " + (changes.Count == 0 ? "no price changed." : string.Join("; ", changes) + ".");
            if (unknown.Count > 0) msg += " Unknown ids ignored: " + string.Join(", ", unknown) + ".";
            if (missing.Count > 0) msg += " Not in the file (unchanged): " + string.Join(", ", missing) + ".";
            HouseMsg(msg, unknown.Count > 0);
            return true;
        }

        /// <summary>Write price / free of every house into sidney_plots.json types[] (only those two fields of those
        /// entries change; the rest of the file stays byte for byte).  The player build reads them at start.</summary>
        public bool WriteHousesToGameData(string path = null)
        {
            bool game = path == null; path = path ?? HouseDataFile;
            if (!File.Exists(path)) { HouseMsg("Could not find " + Rel(path) + " (dev mode must run from the project's Builds/Windows).", true); return false; }
            try
            {
                string text = File.ReadAllText(path);
                if (!PatchHouseTypes(ref text, HouseRows, out string problem)) { HouseMsg("Nothing written: " + problem, true); return false; }
                File.WriteAllText(path, text, new UTF8Encoding(false));
                if (game) foreach (var r in HouseRows) { r.origPrice = r.type.price; r.origFree = r.type.free; }
                HouseMsg("Wrote " + HouseRows.Count + " house prices to " + Rel(path) + ". Rebuild the game (dev build) so the build uses them.", false);
                return true;
            }
            catch (Exception e) { HouseMsg("Writing " + Rel(path) + " failed: " + e.Message, true); return false; }
        }

        /// <summary>Set "price" and "free" in each house's entry of the "types" array of a sidney_plots.json text, then
        /// check that the result still reads and holds exactly those values.</summary>
        public static bool PatchHouseTypes(ref string text, IEnumerable<HouseRow> rows, out string problem)
        {
            problem = null;
            var head = Regex.Match(text, "\"types\"\\s*:\\s*\\[");
            if (!head.Success) { problem = "the file has no \"types\" list."; return false; }
            string s = text;
            var list = rows.ToList();
            foreach (var r in list)
            {
                var idm = new Regex("\"id\"\\s*:\\s*\"" + Regex.Escape(r.type.id) + "\"").Match(s, head.Index);
                if (!idm.Success) { problem = "house '" + r.type.id + "' is not in types[]."; return false; }
                int open = s.LastIndexOf('{', idm.Index), close = open < 0 ? -1 : MatchBrace(s, open);
                if (close < 0) { problem = "the entry of '" + r.type.id + "' could not be delimited."; return false; }
                string obj = s.Substring(open, close - open + 1);
                obj = Regex.Replace(obj, ",\\s*\"free\"\\s*:\\s*(true|false)", "");
                var pm = Regex.Match(obj, "\"price\"\\s*:\\s*-?[0-9.]+");
                string price = "\"price\": " + r.type.price.ToString(CultureInfo.InvariantCulture) + (r.type.free ? ", \"free\": true" : "");
                if (pm.Success) obj = obj.Substring(0, pm.Index) + price + obj.Substring(pm.Index + pm.Length);
                else { var im = Regex.Match(obj, "\"id\"\\s*:\\s*\"[^\"]*\""); obj = obj.Substring(0, im.Index + im.Length) + ", " + price + obj.Substring(im.Index + im.Length); }
                s = s.Substring(0, open) + obj + s.Substring(close + 1);
            }
            // the result must still read, with these values
            var back = SidHousePrices.ReadTypes(s, out var readProblem);
            if (readProblem != null) { problem = "the edited file would not read (" + readProblem + ")."; return false; }
            foreach (var r in list)
                if (!back.TryGetValue(r.type.id, out var e) || e.price != r.type.price || (e.hasFree && e.free) != r.type.free) { problem = "the check after editing failed for '" + r.type.id + "'."; return false; }
            text = s;
            return true;
        }

        static int MatchBrace(string s, int open)
        {
            int depth = 0; bool str = false;
            for (int i = open; i < s.Length; i++)
            {
                char c = s[i];
                if (str) { if (c == '\\') i++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true;
                else if (c == '{') depth++;
                else if (c == '}' && --depth == 0) return i;
            }
            return -1;
        }

        // ================================================================== UI
        void HousesGUI(float W, float H)
        {
            if (!HouseInterior) ShowroomLabels();
            var inv = CultureInfo.InvariantCulture;
            // ---- left: the houses and the file actions
            var r = Panel(new Rect(6, 40, 316, H - 40 - 36));
            houseLeftScroll = GUI.BeginScrollView(new Rect(r.x + 4, r.y + 4, r.width - 8, r.height - 8), houseLeftScroll, new Rect(0, 0, r.width - 26, 760));
            float w = r.width - 26, y = 2;
            void Head(string s) { GUI.Label(new Rect(0, y, w, 18), s, title); y += 20; }
            void Text(string s, GUIStyle st = null) { var g = st ?? wrap; float h = g.CalcHeight(new GUIContent(s), w); GUI.Label(new Rect(0, y, w, h), s, g); y += h + 2; }
            Head("HOUSES & PRICES");
            if (HouseRows.Count == 0) { Text("This build has no house types: the housing install is missing.", bad); GUI.EndScrollView(); return; }
            Text(HouseRows.Count + " houses players can build. Click one; Outside / Inside picks the view (Tab switches, arrows step through them).", wrap);
            for (int i = 0; i < HouseRows.Count; i++)
            {
                var hr = HouseRows[i]; var t = hr.type; bool sel = i == HouseIndex;
                if (sel) GUI.Box(new Rect(0, y, w, 40), GUIContent.none, rowSel);
                if (GUI.Button(new Rect(0, y, w - 116, 40), GUIContent.none, row)) ShowHouse(i, HouseInterior);
                var col = GUI.contentColor; if (hr.Changed) GUI.contentColor = new Color(1, 0.9f, 0.55f);
                GUI.Label(new Rect(4, y + 2, w - 120, 18), (hr.Changed ? "• " : "") + HouseName(t), title);
                GUI.Label(new Rect(4, y + 20, w - 120, 18), (t.free ? "FREE" : t.price.ToString("N0", inv) + " coins") + " · first home " + (FirstHomeCost(t) == 0 ? "free" : FirstHomeCost(t).ToString("N0", inv)), small);
                GUI.contentColor = col;
                if (GUI.Toggle(new Rect(w - 112, y + 9, 54, 22), sel && !HouseInterior, "Outside", GUI.skin.button) && !(sel && !HouseInterior)) ShowHouse(i, false);
                if (GUI.Toggle(new Rect(w - 56, y + 9, 54, 22), sel && HouseInterior, "Inside", GUI.skin.button) && !(sel && HouseInterior)) ShowHouse(i, true);
                y += 44;
            }
            y += 6;
            Head("Export for an AI chat");
            Text("Only the house prices, as a small JSON file with the pricing rules. Paste it into an AI chat and ask for new prices.");
            if (GUI.Button(new Rect(0, y, w / 2 - 2, 22), new GUIContent("Export file", "Ctrl+E: " + Rel(HousesFile)))) ExportHouses();
            if (GUI.Button(new Rect(w / 2, y, w / 2, 22), "Copy to clipboard")) CopyHousesJson(); y += 24;
            GUI.TextField(new Rect(0, y, w - 60, 20), Rel(HousesFile), mono);
            if (GUI.Button(new Rect(w - 56, y, 56, 20), new GUIContent("Folder", "Open the folder in Explorer"))) Application.OpenURL("file:///" + HousesDir.Replace('\\', '/'));
            y += 28;
            Head("Bring the AI's prices back");
            Text("Save the answer over the exported file and press Load file, or copy the answer and press Paste. Only id, price, free and note are read.");
            if (GUI.Button(new Rect(0, y, w / 2 - 2, 22), "Load file")) LoadHousesFile();
            if (GUI.Button(new Rect(w / 2, y, w / 2, 22), "Paste from clipboard")) PasteHouses(); y += 28;
            Head("Use them in the game");
            int changed = HouseRows.Count(x => x.Changed);
            Text(changed == 0 ? "The prices match the game data." : changed + " house(s) differ from the game data. They already apply in this dev session; the game itself uses them once written and rebuilt.", changed == 0 ? wrap : warn);
            bool confirming = Time.unscaledTime < confirmWriteUntil;
            GUI.enabled = changed > 0 || confirming;
            if (GUI.Button(new Rect(0, y, w, 22), new GUIContent(confirming ? "Click again to write " + HouseDataRel.Substring(HouseDataRel.LastIndexOf('/') + 1) : "Write to game data", "Sets price / free in " + HouseDataRel + " types[]; then rebuild with dev build")))
            {
                if (confirming) { confirmWriteUntil = 0; WriteHousesToGameData(); } else confirmWriteUntil = Time.unscaledTime + 4;
            }
            y += 24;
            if (GUI.Button(new Rect(0, y, w, 22), "Reset all to the game data")) ResetAllHouses();
            GUI.enabled = true; y += 28;
            if (!string.IsNullOrEmpty(HousesMessage)) Text(HousesMessage, housesMessageBad ? warn : good);
            GUI.EndScrollView();

            // ---- right: the selected house
            var sr = SelectedHouse; if (sr == null) return;
            if (fieldsFor != sr) RefreshHouseFields();
            var st = sr.type;
            var ir = Panel(new Rect(W - 336, 40, 330, H - 40 - 36));
            houseInspScroll = GUI.BeginScrollView(new Rect(ir.x + 6, ir.y + 6, ir.width - 10, ir.height - 12), houseInspScroll, new Rect(0, 0, ir.width - 28, 820));
            w = ir.width - 28; y = 0;
            Text(HouseName(st), title);
            GUI.TextField(new Rect(0, y, w, 20), st.id, mono); y += 22;
            if (!string.IsNullOrEmpty(st.desc)) Text(st.desc);
            Text((string.IsNullOrEmpty(st.dims) ? "" : st.dims + " · ") + "model " + (st.prefab ? st.prefab.name : "missing") + " · fits " + LotsFor(st) + " of " + (SidHousing.I ? SidHousing.I.plots.Count : 0) + " lots", wrap);
            y += 2;
            if (GUI.Toggle(new Rect(0, y, w / 2 - 2, 24), !HouseInterior, new GUIContent("Exterior (1)", "the house on the grey stage"), GUI.skin.button) && HouseInterior) ShowHouse(HouseIndex, false);
            if (GUI.Toggle(new Rect(w / 2, y, w / 2, 24), HouseInterior, new GUIContent("Interior (2)", "inside, with the ceiling and front walls cut away"), GUI.skin.button) && !HouseInterior) ShowHouse(HouseIndex, true);
            y += 28;
            if (HouseInterior && HouseInteriorPlot != null)
            {
                var lay = HouseInteriorPlot.frame ? HouseInteriorPlot.frame.GetComponent<SidInteriorLayout>() : null;
                bool home = SidHousing.I && SidHousing.I.Mine != null && SidHousing.I.Mine.plot == HouseInteriorPlot;
                Text("Inside: the room of " + HouseInteriorPlot.label + (home ? " (dev mode's own home, with the starter furniture)." : " (nobody lives there in this town state, so it is empty).")
                    + (lay ? " Every house type uses the same '" + lay.houseType + "' interior, " + lay.size.x.ToString("0.#", inv) + " × " + lay.size.y.ToString("0.#", inv) + " m." : ""));
            }
            else
            {
                var slot = stage.FirstOrDefault(s => s.asset == sr.asset);
                if (slot != null && !string.IsNullOrEmpty(slot.error)) Text("Could not show it: " + slot.error, bad);
                else Text("Outside, on the showroom stage, front three-quarters on (1.7 m figure for scale).", wrap);
            }
            if (GUI.Button(new Rect(0, y, w / 2 - 2, 22), "Frame (F)")) FrameHouse();
            GUI.enabled = !HouseInterior; if (GUI.Button(new Rect(w / 2, y, w / 2, 22), Turntable ? "Stop turntable" : "Turntable (Space)")) Turntable = !Turntable; GUI.enabled = true;
            y += 30;

            Head("Price");
            bool nf = GUI.Toggle(new Rect(0, y, w, 20), st.free, " Free: this house costs nothing", tog); y += 22;
            if (nf != st.free) SetHouseFree(sr, nf);
            GUI.Label(new Rect(0, y + 2, 50, 18), st.free ? "Worth" : "Coins", small);
            var npf = GUI.TextField(new Rect(50, y, w - 50, 22), housePriceField ?? "", mono);
            if (npf != housePriceField)
            {
                housePriceField = npf;
                if (int.TryParse(npf.Trim().Replace(",", "").Replace(" ", ""), NumberStyles.Integer, inv, out int pv) && pv >= 0) sr.type.price = Mathf.Min(pv, SidHousePrices.MaxPrice);
            }
            y += 24;
            int[] steps = { -100, -10, 10, 100 };
            for (int i = 0; i < steps.Length; i++)
                if (GUI.Button(new Rect(i * (w / 4), y, w / 4 - 2, 20), (steps[i] > 0 ? "+" : "") + steps[i])) SetHousePrice(sr, st.price + steps[i]);
            y += 24;
            if (st.free) Text("While free, the price only records what the house is worth (it is exported).", wrap);
            Text("Game data: " + SidHousePrices.Describe(sr.origPrice, sr.origFree) + (sr.Changed ? "  →  now " + SidHousePrices.Describe(st.price, st.free) : ""), sr.Changed ? warn : wrap);
            GUI.enabled = sr.Changed; if (GUI.Button(new Rect(0, y, w, 22), "Reset this house")) ResetHouse(sr); GUI.enabled = true; y += 28;

            Head("What players pay");
            int first = FirstHomeCost(st);
            Text("As a first home: " + (first == 0 ? "free" : first.ToString("N0", inv) + " coins") + " (welcome deed: the cheapest house on the lot is free, the others cost the difference). A new game starts with " + NewGameCoins + " coins.");
            var moves = HouseRows.Where(o => o != sr).Select(o => "from " + HouseName(o.type) + " " + Mathf.Max(0, st.Cost - o.type.Cost).ToString("N0", inv)).ToList();
            if (moves.Count > 0) Text("Moving here: " + string.Join(" · ", moves) + " coins.");
            y += 4;
            Head("Note for the AI (exported)");
            var nn = GUI.TextArea(new Rect(0, y, w, 52), houseNoteField ?? "");
            if (nn != houseNoteField) { houseNoteField = nn; sr.note = nn; }
            y += 58;
            GUI.EndScrollView();
        }
    }
}
