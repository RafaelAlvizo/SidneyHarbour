using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Town Planner interface (IMGUI: no assets, no prefabs).  A top bar for the proposal, a left panel with the
    /// searchable object list / reserved areas / developer controls, a right inspector, and a status line.</summary>
    public sealed partial class SidPlanner
    {
        bool help, loadMenu, showValidation, showOriginals = true, showPanel = true, showLabels = true;
        int panelTab;                       // 0 objects, 1 areas, 2 people, 3 dev; -1 hidden
        float devContentH = 1400;
        string search = "", nameField = "town-plan", notesField = "";
        string fx = "", fz = "", fyaw = "", noteField = "", aLabel = "", aNote = "", aw = "", ad = "";
        readonly HashSet<string> listCats = new HashSet<string>(SidPlannerCatalog.Categories);
        bool changedOnly;
        Vector2 listScroll, devScroll, inspScroll, areaScroll, loadScroll;
        float uiScale = 1;
        readonly List<Rect> uiRects = new List<Rect>();
        List<PlanItem> filtered = new List<PlanItem>(); string filterKey;
        GUIStyle tog, panel, title, small, row, rowSel, chip, wrap, warn, bad, good, mono;
        Texture2D bg, bgDark, bgSel;
        int townsfolkSlider = -1, trafficSlider = -1; float hourSlider = 13;
        float autosaveAt; int autosavedRevision = -1;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        bool MouseOverUI()
        {
            if (GUIUtility.hotControl != 0) return true;
            var m = Input.mousePosition; var p = new Vector2(m.x, Screen.height - m.y);
            foreach (var r in uiRects) if (r.Contains(p)) return true;
            return false;
        }

        void RefreshFields()
        {
            var p = Primary;
            if (p != null && Proposal != null)
            {
                var s = Proposal.StateOf(p);
                fx = s.pos.x.ToString("0.###", Inv); fz = s.pos.z.ToString("0.###", Inv); fyaw = s.yaw.ToString("0.##", Inv);
                noteField = Proposal.objectNotes.TryGetValue(p.id, out var n) ? n : "";
            }
            var a = SelectedArea != null && Proposal != null ? Proposal.Area(SelectedArea) : null;
            if (a != null && Selection.Count == 0)
            {
                fx = a.cx.ToString("0.##", Inv); fz = a.cz.ToString("0.##", Inv); fyaw = a.yaw.ToString("0.#", Inv);
                aw = a.width.ToString("0.##", Inv); ad = a.depth.ToString("0.##", Inv); aLabel = a.label; aNote = a.note;
            }
        }

        static bool Num(string s, out float v) => float.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, Inv, out v);

        void Styles()
        {
            if (panel != null) return;
            Texture2D T(Color c) { var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; t.SetPixel(0, 0, c); t.Apply(); return t; }
            bg = T(new Color(0.07f, 0.09f, 0.11f, 0.9f)); bgDark = T(new Color(0.03f, 0.04f, 0.05f, 0.95f)); bgSel = T(new Color(0.85f, 0.65f, 0.15f, 0.55f));
            panel = new GUIStyle(GUI.skin.box) { normal = { background = bg }, padding = new RectOffset(8, 8, 6, 6) };
            title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = 13, normal = { textColor = new Color(1f, 0.88f, 0.55f) } };
            small = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = false, normal = { textColor = new Color(0.82f, 0.86f, 0.9f) } };
            wrap = new GUIStyle(small) { wordWrap = true };
            warn = new GUIStyle(wrap) { normal = { textColor = new Color(1f, 0.7f, 0.3f) } };
            bad = new GUIStyle(wrap) { normal = { textColor = new Color(1f, 0.45f, 0.4f) } };
            good = new GUIStyle(wrap) { normal = { textColor = new Color(0.55f, 0.95f, 0.6f) } };
            mono = new GUIStyle(GUI.skin.textField) { fontSize = 11 };
            row = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = false, padding = new RectOffset(4, 4, 1, 1), clipping = TextClipping.Clip, normal = { textColor = new Color(0.9f, 0.92f, 0.95f) } };
            rowSel = new GUIStyle(row) { normal = { background = bgSel, textColor = Color.white } };
            chip = new GUIStyle(GUI.skin.button) { fontSize = 10, padding = new RectOffset(4, 4, 2, 2) };
            tog = new GUIStyle(GUI.skin.toggle) { fontSize = 11, normal = { textColor = new Color(0.82f, 0.86f, 0.9f) }, onNormal = { textColor = Color.white } };
        }

        Rect Panel(Rect r)
        {
            GUI.Box(r, GUIContent.none, panel);
            uiRects.Add(new Rect(r.x * uiScale, r.y * uiScale, r.width * uiScale, r.height * uiScale));
            return r;
        }

        void OnGUI()
        {
            if (Event.current.type == EventType.Layout) uiRects.Clear();
            Styles();
            uiScale = Mathf.Clamp(Screen.height / 900f, 1f, 2f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1));
            float W = Screen.width / uiScale, H = Screen.height / uiScale;
            GUI.depth = -100;
            if (!string.IsNullOrEmpty(Failure)) { var r = Panel(new Rect(W / 2 - 260, 60, 520, 90)); GUI.Label(new Rect(r.x + 10, r.y + 8, 500, 20), "Town Planner could not start", title); GUI.Label(new Rect(r.x + 10, r.y + 30, 500, 56), Failure, wrap); return; }
            if (!Ready) { var r = Panel(new Rect(W / 2 - 200, 60, 400, 40)); GUI.Label(new Rect(r.x + 10, r.y + 10, 380, 20), "Town Planner: starting the game and reading the town...", small); return; }
            if (photoCapturing) return;                         // nothing of ours on a photo
            if (CurrentView == View.Character)
            {
                var r = Panel(new Rect(W / 2 - 170, H - 64, 340, 26));     // above the game's control hint, clear of its toasts
                GUI.Label(new Rect(r.x + 8, r.y + 4, 330, 18), "Town Planner · playing as the character · F2 back to planning", small);
                StatsOverlay(W);
                return;
            }
            if (photoMode) { PhotoGUI(W, H); StatsOverlay(W); return; }
            if (CurrentView == View.Showroom)
            {
                ShowroomLabels();
                TopBar(W);
                ShowroomGUI(W, H);
                BottomBar(W, H);
                if (help) Help(W, H);
                StatsOverlay(W);
                if (Event.current.type == EventType.Repaint) Autosave();
                return;
            }
            if (CurrentView == View.Houses)
            {
                TopBar(W);
                HousesGUI(W, H);
                BottomBar(W, H);
                if (help) Help(W, H);
                StatsOverlay(W);
                if (Event.current.type == EventType.Repaint) Autosave();
                return;
            }
            WorldLabels();
            PeopleLabels();
            TopBar(W);
            if (showPanel && panelTab >= 0) LeftPanel(H);
            Inspector(W, H);
            BottomBar(W, H);
            if (loadMenu) LoadMenu();
            if (help) Help(W, H);
            StatsOverlay(W);
            if (Event.current.type == EventType.Repaint) Autosave();
        }

        void Autosave()
        {
            if (Proposal == null || Proposal.Revision == autosavedRevision || Time.unscaledTime < autosaveAt) return;
            autosaveAt = Time.unscaledTime + 30; autosavedRevision = Proposal.Revision;
            try
            {
                var keep = Proposal.name; Proposal.name = "_autosave";
                SidPlannerIO.Save(Proposal, TownState, out _); Proposal.name = keep;
            }
            catch (Exception e) { Debug.LogWarning("TOWN_PLANNER autosave failed: " + e.Message); }
        }

        // ---------------------------------------------------------------- top bar
        void TopBar(float W)
        {
            var r = Panel(new Rect(0, 0, W, 34));
            float x = 8, y = 6;
            GUI.Label(new Rect(x, y + 2, 120, 20), "TOWN PLANNER", title); x += 124;
            GUI.Label(new Rect(x, y + 3, 40, 20), "Name", small); x += 36;
            var nn = GUI.TextField(new Rect(x, y, 150, 22), nameField ?? ""); if (nn != nameField) { nameField = nn; Proposal.name = SidPlannerIO.SafeName(nn); }
            x += 156;
            if (GUI.Button(new Rect(x, y, 52, 22), new GUIContent("Save", "Ctrl+S: Reports/Sidney/TownPlanner/Proposals"))) SaveProposal(); x += 54;
            if (GUI.Button(new Rect(x, y, 60, 22), new GUIContent("Load...", "Ctrl+O"))) loadMenu = !loadMenu; x += 62;
            if (GUI.Button(new Rect(x, y, 62, 22), new GUIContent("Export", "Ctrl+E: JSON + Markdown in Reports/Sidney/TownPlanner/Exports"))) ExportProposal(); x += 72;
            GUI.enabled = Proposal.CanUndo; if (GUI.Button(new Rect(x, y, 52, 22), new GUIContent("Undo", "Ctrl+Z " + Proposal.UndoLabel))) DoUndo(); x += 54;
            GUI.enabled = Proposal.CanRedo; if (GUI.Button(new Rect(x, y, 52, 22), new GUIContent("Redo", "Ctrl+Y " + Proposal.RedoLabel))) DoRedo(); x += 54;
            GUI.enabled = Proposal.edits.Count > 0 || Proposal.areas.Count > 0;
            if (GUI.Button(new Rect(x, y, 70, 22), new GUIContent("Reset all", "Back to the original layout (undoable)"))) { Proposal.ResetAll(); ClearSelection(); Status("Proposal reset to the original town (Ctrl+Z undoes it).", 4); }
            GUI.enabled = true; x += 80;
            float rx = W - 8;
            rx -= 26; if (GUI.Button(new Rect(rx, y, 24, 22), new GUIContent("?", "F1 controls"))) help = !help;
            rx -= 92; if (GUI.Button(new Rect(rx, y, 90, 22), new GUIContent("Character", "F2: play as the character"))) EnterCharacter();
            rx -= 62; if (GUI.Button(new Rect(rx, y, 60, 22), new GUIContent("Photo", "F5: photo mode"))) SetPhotoMode(true);
            rx -= 70; if (GUI.Toggle(new Rect(rx, y, 68, 22), CurrentView == View.Houses, new GUIContent("Houses", "F6: every house outside and inside, with its price (export for an AI chat)"), GUI.skin.button) != (CurrentView == View.Houses)) { if (CurrentView == View.Houses) EnterPlanning(View.Fly); else EnterHouses(); }
            rx -= 86; if (GUI.Toggle(new Rect(rx, y, 84, 22), CurrentView == View.Showroom, new GUIContent("Showroom", "F4: look at assets one by one on a grey stage"), GUI.skin.button) != (CurrentView == View.Showroom)) { if (CurrentView == View.Showroom) EnterPlanning(View.Fly); else EnterShowroom(); }
            rx -= 62; if (GUI.Toggle(new Rect(rx, y, 60, 22), CurrentView == View.Top, new GUIContent("Top", "T / F3: top-down plan"), GUI.skin.button) && CurrentView != View.Top) EnterPlanning(View.Top);
            rx -= 52; if (GUI.Toggle(new Rect(rx, y, 50, 22), CurrentView == View.Fly, new GUIContent("Fly", "free-fly camera"), GUI.skin.button) && CurrentView != View.Fly) EnterPlanning(View.Fly);
            rx -= 66; if (GUI.Toggle(new Rect(rx, y, 64, 22), CurrentTool == Tool.Area, new GUIContent("Area", "2: draw a reserved area"), GUI.skin.button) != (CurrentTool == Tool.Area)) CurrentTool = CurrentTool == Tool.Area ? Tool.Select : Tool.Area;
            rx -= 62; if (GUI.Toggle(new Rect(rx, y, 60, 22), CurrentTool == Tool.Select, new GUIContent("Select", "1"), GUI.skin.button) && CurrentTool != Tool.Select) CurrentTool = Tool.Select;
        }

        void LoadMenu()
        {
            var files = SidPlannerIO.SavedProposals().ToList();
            float h = Mathf.Min(320, 30 + Mathf.Max(1, files.Count) * 22);
            var r = Panel(new Rect(320, 36, 420, h));
            GUI.Label(new Rect(r.x + 8, r.y + 4, 400, 18), files.Count == 0 ? "No saved proposals yet (Save writes Reports/Sidney/TownPlanner/Proposals)." : "Load a proposal (it is checked against this town):", small);
            loadScroll = GUI.BeginScrollView(new Rect(r.x + 4, r.y + 24, r.width - 8, r.height - 28), loadScroll, new Rect(0, 0, r.width - 26, files.Count * 22));
            for (int i = 0; i < files.Count; i++)
            {
                string f = files[i]; string tag = f.Contains(Path.DirectorySeparatorChar + "Exports" + Path.DirectorySeparatorChar) || f.Contains("/Exports/") ? "export" : "saved";
                if (GUI.Button(new Rect(0, i * 22, r.width - 30, 20), Path.GetFileName(f).Replace(".townplan.json", "") + "   (" + tag + ", " + File.GetLastWriteTime(f).ToString("MMM d HH:mm") + ")")) { loadMenu = false; LoadProposal(f); }
            }
            GUI.EndScrollView();
        }

        // ---------------------------------------------------------------- left panel
        void LeftPanel(float H)
        {
            var r = Panel(new Rect(6, 40, 316, H - 40 - 36));
            string[] tabs = { "Objects", "Areas", "People", "Dev" };
            for (int i = 0; i < 4; i++) if (GUI.Toggle(new Rect(r.x + 8 + i * 66, r.y + 6, 64, 22), panelTab == i, tabs[i], GUI.skin.button)) panelTab = i;
            if (GUI.Button(new Rect(r.xMax - 30, r.y + 6, 22, 22), new GUIContent("<", "L: hide the panel"))) panelTab = -1;
            var body = new Rect(r.x + 8, r.y + 34, r.width - 16, r.height - 40);
            if (panelTab == 0) ObjectList(body); else if (panelTab == 1) AreaList(body); else if (panelTab == 2) PeopleList(body); else DevPanel(body);
        }

        void ObjectList(Rect r)
        {
            float y = r.y;
            GUI.Label(new Rect(r.x, y + 2, 46, 18), "Search", small);
            search = GUI.TextField(new Rect(r.x + 48, y, r.width - 48, 20), search ?? ""); y += 24;
            float cx = r.x;
            foreach (var c in SidPlannerCatalog.Categories)
            {
                int n = Catalog.Items.Count(i => i.category == c); if (n == 0) continue;
                string lbl = c.Replace("Street ", "").Replace(" & ", "/") + " " + n;
                float w = chip.CalcSize(new GUIContent(lbl)).x + 4;
                if (cx + w > r.xMax) { cx = r.x; y += 20; }
                bool on = listCats.Contains(c);
                bool now = GUI.Toggle(new Rect(cx, y, w, 18), on, lbl, chip);
                if (now != on) { if (Event.current.shift || Event.current.alt) { listCats.Clear(); listCats.Add(c); } else if (now) listCats.Add(c); else listCats.Remove(c); }
                cx += w + 2;
            }
            y += 22;
            changedOnly = GUI.Toggle(new Rect(r.x, y, 110, 18), changedOnly, " changed only", tog);
            groupSelect = GUI.Toggle(new Rect(r.x + 112, y, 190, 18), groupSelect, new GUIContent(" select whole structures", "A house selects its yard and mailbox; Alt+click picks one piece"), tog);
            y += 20;
            string key = search + "|" + string.Join(",", listCats) + "|" + changedOnly + "|" + Proposal.Revision + "|" + Catalog.Items.Count;
            if (key != filterKey)
            {
                filterKey = key; string q = (search ?? "").Trim().ToLowerInvariant();
                filtered = Catalog.Items.Where(i => listCats.Contains(i.category) && (!changedOnly || Proposal.Changed(i))
                    && (q.Length == 0 || i.name.ToLowerInvariant().Contains(q) || i.id.ToLowerInvariant().Contains(q) || (i.groupId ?? "").ToLowerInvariant().Contains(q)
                        || (Catalog.Group(i.groupId)?.label ?? "").ToLowerInvariant().Contains(q)))
                    .OrderBy(i => Array.IndexOf(SidPlannerCatalog.Categories, i.category)).ThenBy(i => i.name, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.id, StringComparer.Ordinal).ToList();
            }
            GUI.Label(new Rect(r.x, y, r.width, 18), filtered.Count + " shown · click selects · double-click frames · Shift adds", small); y += 18;
            const float RowH = 18;
            var view = new Rect(r.x, y, r.width, r.yMax - y);
            listScroll = GUI.BeginScrollView(view, listScroll, new Rect(0, 0, view.width - 16, filtered.Count * RowH));
            int first = Mathf.Max(0, (int)(listScroll.y / RowH) - 1), last = Mathf.Min(filtered.Count, first + (int)(view.height / RowH) + 3);
            for (int i = first; i < last; i++)
            {
                var it = filtered[i]; var rr = new Rect(0, i * RowH, view.width - 16, RowH);
                bool sel = Selection.Contains(it.id);
                string mark = Proposal.Removed(it) ? "× " : Proposal.Moved(it) ? "• " : "   ";
                string extra = it.hiddenByGame && !it.root.gameObject.activeInHierarchy ? "  (hidden in this town state)" : "";
                var st = sel ? rowSel : row;
                var col = GUI.contentColor;
                if (Proposal.Removed(it)) GUI.contentColor = new Color(1, 0.55f, 0.5f); else if (Proposal.Moved(it)) GUI.contentColor = new Color(1, 0.9f, 0.55f); else if (extra.StartsWith("  (")) GUI.contentColor = new Color(0.6f, 0.62f, 0.66f);
                if (GUI.Button(rr, mark + it.name + extra, st))
                {
                    var e = Event.current;
                    Select(it.id, e.shift || e.control, e.alt);
                    if (e.clickCount > 1 || lastRowClick == it.id && Time.unscaledTime - lastRowTime < 0.35f) FrameSelection();
                    lastRowClick = it.id; lastRowTime = Time.unscaledTime;
                }
                GUI.contentColor = col;
            }
            GUI.EndScrollView();
        }
        string lastRowClick, fieldKey; float lastRowTime;

        void AreaList(Rect r)
        {
            float y = r.y;
            GUI.Label(new Rect(r.x, y, r.width, 54), "Reserved areas are planning annotations: a labelled rectangle with a purpose (\"future arcade\"). They are exported with the objects inside them, and never delete anything by themselves.", wrap); y += 58;
            if (GUI.Button(new Rect(r.x, y, 145, 22), new GUIContent("Draw area (2)", "then drag on the ground"))) CurrentTool = Tool.Area;
            GUI.enabled = Selection.Count > 0;
            if (GUI.Button(new Rect(r.x + 150, y, 150, 22), "Around selection")) AreaAroundSelection();
            GUI.enabled = true; y += 28;
            areaScroll = GUI.BeginScrollView(new Rect(r.x, y, r.width, r.yMax - y), areaScroll, new Rect(0, 0, r.width - 16, Proposal.areas.Count * 22));
            for (int i = 0; i < Proposal.areas.Count; i++)
            {
                var a = Proposal.areas[i];
                if (GUI.Button(new Rect(0, i * 22, r.width - 16, 20), a.label + "  " + a.width.ToString("0.#", Inv) + " x " + a.depth.ToString("0.#", Inv) + " m", a.id == SelectedArea ? rowSel : row))
                { Selection.Clear(); SelectedArea = a.id; RefreshFields(); FrameSelection(); }
            }
            GUI.EndScrollView();
        }

        void DevPanel(Rect r)
        {
            devScroll = GUI.BeginScrollView(r, devScroll, new Rect(0, 0, r.width - 16, devContentH));
            float w = r.width - 16, y = 0;
            void Head(string s) { GUI.Label(new Rect(0, y, w, 18), s, title); y += 20; }
            void Text(string s, GUIStyle st = null, float h = 18) { GUI.Label(new Rect(0, y, w, h), s, st ?? small); y += h; }

            Head("Town state");
            Text(TownState.StartsWith("settled") ? "Settled: every resident home stands (" + TownState + ")." : TownState == "new-life" ? "New life: homes on the lots are hidden while choosing a home." : TownState, wrap, 30);
            if (TownState == "new-life" && GUI.Button(new Rect(0, y, w, 22), "Settle the town (claims the first free plot)")) SettleNow();
            if (TownState == "new-life") y += 26;
            Text("There is no 'town phase' or development stage in this project; the housing state above is the game's own. It is recorded in exports.", wrap, 44);

            Head("Character");
            if (GUI.Button(new Rect(0, y, w / 3 - 2, 22), PlayerSpawned ? "Move here" : "Spawn")) SpawnPlayer();
            GUI.enabled = PlayerSpawned; if (GUI.Button(new Rect(w / 3, y, w / 3 - 2, 22), "Despawn")) DespawnPlayer(); GUI.enabled = true;
            if (GUI.Button(new Rect(2 * w / 3, y, w / 3, 22), "Play (F2)")) EnterCharacter(); y += 28;

            Head("Simulation (temporary)");
            if (GUI.Button(new Rect(0, y, w, 22), Paused ? "Resume simulation (P)" : "Pause simulation (P)")) SetPaused(!Paused); y += 26;
            Text("Time of day " + Mathf.FloorToInt(hourSlider).ToString("00") + ":" + Mathf.FloorToInt((hourSlider % 1) * 60).ToString("00"));
            float hs = GUI.HorizontalSlider(new Rect(0, y, w, 16), hourSlider, 5, 23); y += 18;
            if (Mathf.Abs(hs - hourSlider) > 0.01f) { hourSlider = hs; SetHour(hs); }
            if (GUI.Button(new Rect(0, y, w / 3 - 2, 20), "Sunny")) SetWeather(1);
            if (GUI.Button(new Rect(w / 3, y, w / 3 - 2, 20), "Forecast")) SetWeather(0);
            if (GUI.Button(new Rect(2 * w / 3, y, w / 3, 20), "Rain")) SetWeather(2); y += 26;
            if (townsfolkSlider < 0) townsfolkSlider = TownsfolkActive;
            Text("Townsfolk out: " + townsfolkSlider + " / " + TownsfolkTotal + " (the scene's strollers)");
            int tf = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(0, y, w - 60, 16), townsfolkSlider, 0, TownsfolkTotal));
            if (GUI.Button(new Rect(w - 56, y - 2, 56, 18), "Clear")) tf = 0; y += 20;
            if (tf != townsfolkSlider) { townsfolkSlider = tf; SetTownsfolk(tf); }
            if (trafficSlider < 0) trafficSlider = TrafficCount;
            Text("Traffic cars: " + TrafficCount + " (limit " + MaxTraffic + ")");
            int tc = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(0, y, w - 60, 16), trafficSlider, 0, MaxTraffic));
            if (GUI.Button(new Rect(w - 56, y - 2, 56, 18), "Clear")) tc = 0; y += 22;
            if (tc != trafficSlider) { trafficSlider = tc; SetTraffic(tc); }

            Head("Visibility (view only, never exported)");
            Text("Hiding a layer does not remove anything. Only 'Remove' (Del) goes into a proposal.", warn, 30);
            int col = 0;
            foreach (var l in SidPlannerCatalog.Categories.Concat(ExtraLayers))
            {
                bool hidden = IsLayerHidden(l);
                bool show = GUI.Toggle(new Rect(col == 0 ? 0 : w / 2, y, w / 2 - 2, 18), !hidden, " " + l, tog);
                if (show == hidden) SetLayer(l, !show);
                if (++col == 2) { col = 0; y += 18; }
            }
            if (col == 1) y += 18;
            y += 4;
            showOriginals = GUI.Toggle(new Rect(0, y, w, 18), showOriginals, " outline where moved objects stood", tog); y += 18;
            showLabels = GUI.Toggle(new Rect(0, y, w, 18), showLabels, " labels on selection and areas", tog); y += 18;
            showInCharacter = GUI.Toggle(new Rect(0, y, w, 18), showInCharacter, " outlines while playing the character", tog); y += 22;

            Head("Snapping");
            snap = GUI.Toggle(new Rect(0, y, w, 18), snap, " snap to grid (G; hold Ctrl while dragging to invert)", tog); y += 20;
            Text("Grid");
            float[] grids = { 0.1f, 0.25f, 0.5f, 1, 2, 5 };
            for (int i = 0; i < grids.Length; i++) if (GUI.Toggle(new Rect(i * (w / grids.Length), y, w / grids.Length - 2, 18), Mathf.Approximately(grid, grids[i]), grids[i].ToString("0.##", Inv) + " m", chip)) grid = grids[i];
            y += 22; Text("Rotation step");
            float[] rots = { 1, 5, 15, 45, 90 };
            for (int i = 0; i < rots.Length; i++) if (GUI.Toggle(new Rect(i * (w / rots.Length), y, w / rots.Length - 2, 18), Mathf.Approximately(rotSnap, rots[i]), rots[i] + "°", chip)) rotSnap = rots[i];
            y += 26;
            Head("Camera");
            Text("Fly speed " + flySpeed.ToString("0", Inv) + " m/s (wheel while holding the right button)");
            flySpeed = GUI.HorizontalSlider(new Rect(0, y, w, 16), flySpeed, 1, 200); y += 20;
            if (GUI.Button(new Rect(0, y, w / 2 - 2, 22), "Reset camera (H)")) ResetCamera();
            if (GUI.Button(new Rect(w / 2, y, w / 2, 22), "Frame selection (F)")) FrameSelection(); y += 30;
            y = DevTools(y, w) + 10;
            if (Event.current.type == EventType.Repaint) devContentH = y;
            GUI.EndScrollView();
        }

        // ---------------------------------------------------------------- inspector
        void Inspector(float W, float H)
        {
            bool validation = showValidation || Proposal.unresolved.Count > 0;
            var p = Primary; var a = SelectedArea != null && Selection.Count == 0 ? Proposal.Area(SelectedArea) : null;
            if (p == null && a == null && !validation) return;
            string fk = (p != null ? p.id : a != null ? a.id : "") + "#" + Proposal.Revision;
            if (fk != fieldKey && GUIUtility.keyboardControl == 0) { fieldKey = fk; RefreshFields(); }
            var r = Panel(new Rect(W - 336, 40, 330, H - 40 - 36));
            inspScroll = GUI.BeginScrollView(new Rect(r.x + 6, r.y + 6, r.width - 10, r.height - 12), inspScroll, new Rect(0, 0, r.width - 28, 900));
            float w = r.width - 28, y = 0;
            void Text(string s, GUIStyle st = null) { var g = st ?? wrap; float h = g.CalcHeight(new GUIContent(s), w); GUI.Label(new Rect(0, y, w, h), s, g); y += h + 1; }
            void Field(string label, ref string v, float x, float fw) { GUI.Label(new Rect(x, y + 1, 28, 18), label, small); v = GUI.TextField(new Rect(x + 26, y, fw - 28, 20), v ?? "", mono); }

            if (validation)
            {
                GUI.Label(new Rect(0, y, w, 18), "Proposal check", title); y += 20;
                if (LastLoad != null) foreach (var l in LastLoad.lines) Text(l, LastLoad.baselineSame && Proposal.unresolved.Count == 0 ? good : warn);
                if (Proposal.unresolved.Count == 0) Text("All changes resolved against this town.", good);
                else Text("Unresolved changes are kept in the proposal and exported until you decide. They are not drawn and never applied to another object.", warn);
                foreach (var u in Proposal.unresolved.ToList())
                {
                    Text("• " + u.id + " - " + u.reason + ": " + u.detail, u.reason == "missing" ? bad : warn);
                    float bx = 0;
                    if (u.reason != "missing") { if (GUI.Button(new Rect(bx, y, 120, 20), "Apply anyway")) { SidPlannerIO.ApplyUnresolved(Proposal, u); Status("Applied " + u.id + " on its current position.", 3); } bx += 124; if (GUI.Button(new Rect(bx, y, 60, 20), "Show")) { Select(u.id, false, true); FrameSelection(); } bx += 64; }
                    if (GUI.Button(new Rect(bx, y, 70, 20), "Discard")) { Proposal.unresolved.Remove(u); Status("Discarded the unresolved change for " + u.id + ".", 3); }
                    y += 24;
                }
                if (GUI.Button(new Rect(0, y, 80, 20), "Close")) { showValidation = false; }
                y += 30;
            }
            if (p != null)
            {
                var s = Proposal.StateOf(p); var g = Catalog.Group(p.groupId);
                GUI.Label(new Rect(0, y, w, 18), Selection.Count > 1 ? Selection.Count + " selected · primary:" : "Selected", small); y += 16;
                Text(p.name, title);
                GUI.TextField(new Rect(0, y, w, 20), p.id, mono); y += 22;
                Text(p.category + (string.IsNullOrEmpty(p.prefab) ? "" : " · " + p.prefab));
                Text("Source: " + p.sourceKind + " · " + p.sourceFile + (string.IsNullOrEmpty(p.sourceRef) ? "" : " · " + p.sourceRef) + (p.matchDistance >= 0 ? " · matched at " + p.matchDistance.ToString("0.00", Inv) + " m" : ""));
                if (g != null) Text("Part of " + g.label + " (" + g.kind + ", " + g.members.Count + " pieces). " + (groupSelect ? "The whole structure is selected; Alt+click picks one piece." : "Structure selection is off."), good);
                if (!string.IsNullOrEmpty(p.protectedNote)) Text(p.protectedNote, warn);
                if (!string.IsNullOrEmpty(p.sceneNote)) Text(p.sceneNote);
                if (!p.root.gameObject.activeInHierarchy) Text("Hidden by the game in this town state.", warn);
                y += 4;
                Text("Original  " + new PlanPose(p.origPos, p.origYaw));
                Text((s.removed ? "Planned   REMOVED" : "Planned   " + new PlanPose(s.pos, s.yaw)), s.removed ? bad : Proposal.Changed(p) ? warn : small);
                y += 2;
                Field("X", ref fx, 0, w * 0.36f); Field("Z", ref fz, w * 0.36f, w * 0.36f); Field("Yaw", ref fyaw, w * 0.72f, w * 0.28f); y += 24;
                if (GUI.Button(new Rect(0, y, w / 2 - 2, 22), new GUIContent("Apply values", "Moves the primary there; the rest of the selection follows")))
                {
                    if (Num(fx, out var vx) && Num(fz, out var vz) && Num(fyaw, out var vy)) PlacePrimary(vx, vz, vy); else Status("Type numbers for X, Z and yaw (metres, degrees).", 3);
                }
                if (GUI.Button(new Rect(w / 2, y, w / 4 - 2, 22), "-" + rotSnap + "°")) RotateSelectionBy(-rotSnap);
                if (GUI.Button(new Rect(w * 3 / 4, y, w / 4, 22), "+" + rotSnap + "°")) RotateSelectionBy(rotSnap);
                y += 26;
                bool allRemoved = SelectedItems().All(Proposal.Removed);
                if (GUI.Button(new Rect(0, y, w / 3 - 2, 22), allRemoved ? "Restore (Del)" : "Remove (Del)")) ToggleRemove();
                if (GUI.Button(new Rect(w / 3, y, w / 3 - 2, 22), "Reset (Shift+R)")) ResetSelection();
                if (GUI.Button(new Rect(2 * w / 3, y, w / 3, 22), "Frame (F)")) FrameSelection(); y += 28;
                GUI.Label(new Rect(0, y, w, 18), "Note for the implementer (this object)", small); y += 18;
                var nn = GUI.TextArea(new Rect(0, y, w, 40), noteField ?? "");
                if (nn != noteField) { noteField = nn; if (string.IsNullOrWhiteSpace(nn)) Proposal.objectNotes.Remove(p.id); else Proposal.objectNotes[p.id] = nn; }
                y += 46;
                if (Selection.Count > 1)
                {
                    var cats = SelectedItems().GroupBy(i => i.category).Select(x => x.Count() + " " + x.Key.ToLowerInvariant());
                    Text("Selection: " + string.Join(", ", cats) + ".");
                }
            }
            else if (a != null)
            {
                GUI.Label(new Rect(0, y, w, 18), "Reserved area · " + a.id, title); y += 22;
                GUI.Label(new Rect(0, y + 1, 50, 18), "Label", small); aLabel = GUI.TextField(new Rect(50, y, w - 50, 20), aLabel ?? ""); y += 24;
                GUI.Label(new Rect(0, y, w, 18), "Purpose / note", small); y += 18;
                aNote = GUI.TextArea(new Rect(0, y, w, 52), aNote ?? ""); y += 56;
                Field("X", ref fx, 0, w * 0.36f); Field("Z", ref fz, w * 0.36f, w * 0.36f); Field("Yaw", ref fyaw, w * 0.72f, w * 0.28f); y += 24;
                Field("W", ref aw, 0, w * 0.5f); Field("D", ref ad, w * 0.5f, w * 0.5f); y += 24;
                if (GUI.Button(new Rect(0, y, w / 2 - 2, 22), "Apply"))
                {
                    var b = a.Clone(); b.label = string.IsNullOrWhiteSpace(aLabel) ? a.label : aLabel.Trim(); b.note = aNote ?? "";
                    if (Num(fx, out var v1)) b.cx = v1; if (Num(fz, out var v2)) b.cz = v2; if (Num(fyaw, out var v3)) b.yaw = SidPlannerMath.Yaw360(v3);
                    if (Num(aw, out var v4)) b.width = Mathf.Max(0.5f, v4); if (Num(ad, out var v5)) b.depth = Mathf.Max(0.5f, v5);
                    Proposal.SetArea(a.id, b); RefreshFields();
                }
                if (GUI.Button(new Rect(w / 2, y, w / 2, 22), "Delete area")) DeleteArea(a.id);
                y += 28;
                int inside = 0, removedIn = 0, standing = 0;
                foreach (var it in Catalog.Items)
                {
                    var s = Proposal.StateOf(it);
                    if (!a.Contains(it.origPos) && !(a.Contains(s.pos) && !s.removed)) continue;
                    inside++; if (s.removed) removedIn++; else if (a.Contains(s.pos) && it.root.gameObject.activeInHierarchy) standing++;
                }
                Text(inside + " objects inside · " + removedIn + " marked for removal · " + standing + " still standing.", standing > 0 ? warn : good);
                if (standing > 0 && GUI.Button(new Rect(0, y, w, 22), "Select the objects still standing inside"))
                {
                    var keep = a.id; Selection.Clear();
                    foreach (var it in Catalog.Items) { var s = Proposal.StateOf(it); if (!s.removed && a.Contains(s.pos) && it.root.gameObject.activeInHierarchy && !LayerHidden(it)) Selection.Add(it.id); }
                    SelectedArea = keep; RefreshFields();
                }
                y += 26;
                Text("Changes to the area apply with 'Apply'. Arrows / [ ] move and turn it; the handles drag it.");
            }
            GUI.EndScrollView();
        }

        // ---------------------------------------------------------------- bottom bar, labels, help
        void BottomBar(float W, float H)
        {
            var r = Panel(new Rect(0, H - 30, W, 30));
            string tip = GUI.tooltip;
            string s = !string.IsNullOrEmpty(tip) ? tip : Time.unscaledTime < statusUntil ? status
                : CurrentView == View.Houses ? "Houses: arrows next house · Tab / 1 / 2 exterior or interior · right-drag orbit · middle-drag pan · wheel zoom · F frame · Ctrl+E export prices · F6 / Esc back to town"
                : CurrentView == View.Showroom ? "Showroom: right-drag orbit · middle-drag pan · wheel zoom · Space turntable · 1 front 2 side 3 top 4 three-quarter · F frame · Shift+click compares · F4 / Esc back to town"
                : CurrentTool == Tool.Area ? "Area tool: drag on the ground to mark a reserved area. Esc cancels."
                : (CurrentView == View.Top ? "Top view: WASD / right-drag pan · wheel zoom · " : "Fly: right-drag look · WASD QE move · Shift fast · Alt slow · wheel forward (speed while looking) · ")
                  + "click select · drag move · handles: arrows / ring · [ ] turn · Del remove · Ctrl+Z undo · F frame · T top · F1 help";
            int moved = Proposal.edits.Count(k => !k.Value.removed), removed = Proposal.edits.Count(k => k.Value.removed);
            string counts = moved + " moved · " + removed + " removed · " + Proposal.areas.Count + " areas" + (Proposal.unresolved.Count > 0 ? " · " + Proposal.unresolved.Count + " UNRESOLVED" : "")
                + " | " + (Paused ? "PAUSED · " : "") + (PreviewOriginal ? "ORIGINAL · " : "") + (snap ? "snap " + grid.ToString("0.##", Inv) + " m/" + rotSnap + "°" : "no snap");
            float cw = small.CalcSize(new GUIContent(counts)).x + 8;
            GUI.Label(new Rect(8, r.y + 7, W - cw - 20, 18), s, small);
            GUI.Label(new Rect(W - cw - 4, r.y + 7, cw, 18), counts, Proposal.unresolved.Count > 0 || PreviewOriginal ? warn : small);
        }

        void WorldLabels()
        {
            if (!showLabels || !cam) return;
            void Label(Vector3 w, string text, GUIStyle st)
            {
                var sp = cam.WorldToScreenPoint(w); if (sp.z <= 0) return;
                var size = st.CalcSize(new GUIContent(text));
                var rr = new Rect(sp.x / uiScale - size.x / 2, (Screen.height - sp.y) / uiScale - size.y - 4, size.x + 6, size.y);
                GUI.Box(rr, GUIContent.none, panel); GUI.Label(rr, text, st);
            }
            var p = Primary;
            if (p != null) { var s = Proposal.StateOf(p); Label(s.pos + Vector3.up * (p.local.max.y + 0.5f), p.name + (s.removed ? " - REMOVE" : Proposal.Changed(p) ? " - moved" : ""), s.removed ? bad : small); }
            foreach (var a in Proposal.areas) Label(new Vector3(a.cx, GroundY(new Vector3(a.cx, 0, a.cz)) + 1, a.cz), a.label, a.id == SelectedArea ? title : small);
            if (hover != null && hover != p) { var s = Proposal.StateOf(hover); Label(s.pos + Vector3.up * (hover.local.max.y + 0.3f), hover.name, small); }
        }

        void Help(float W, float H)
        {
            var r = Panel(new Rect(W / 2 - 350, 60, 700, Mathf.Min(H - 120, 640)));
            string t =
"<b>Town Planner - controls</b>\n\n" +
"<b>Camera</b>   Fly: hold right mouse + move to look · W A S D move · Q / E down / up · Shift ×5 · Alt slow · wheel: forward (with right mouse: speed) · middle-drag pan\n" +
"                  Top view (T or F3): W A S D or right-drag pan · wheel zoom at the cursor · F frame selection · H / Home reset camera\n" +
"<b>Select</b>       click an object · Shift/Ctrl+click add or remove · drag on empty ground: box select · Alt+click one piece of a structure\n" +
"                  search and filter in the Objects list (L toggles the panel) · Esc clears\n" +
"<b>Edit</b>           drag a selected object, or the gizmo: red arrow X, blue arrow Z, centre square free, green ring rotates\n" +
"                  arrows nudge by the grid · [ ] turn by the rotation step (Shift: 1°) · G snap on/off (hold Ctrl to invert while dragging)\n" +
"                  type X / Z / yaw in the inspector · Del remove / restore · Shift+R reset selection · Reset all in the top bar\n" +
"<b>Areas</b>         2 or 'Area' then drag on the ground: a reserved area with a label and a purpose · 1 back to select\n" +
"<b>Proposal</b>    Ctrl+Z / Ctrl+Y undo / redo · Ctrl+S save · Ctrl+O load (checked against this town) · Ctrl+E export JSON + Markdown\n" +
"<b>Developer</b>  F2 play as the character / back · P pause the simulation · J put the character where the mouse points · F9 performance overlay\n" +
"                  Dev tab: go to places, start a minigame, dev-save cheats, accessibility preview, townsfolk / traffic counts, time, weather,\n" +
"                  view-only layers (hiding is never a removal) · People tab: every resident, what they are doing and their day\n" +
"<b>Showroom</b>   F4: assets one by one on a grey stage (town buildings, old buildings, house presets, furniture, props, characters),\n" +
"                  sizes, triangles, materials, side-by-side comparison, and proposed tint / scale / catalogue changes (saved with the proposal)\n" +
"<b>Houses</b>       F6: each house players can build, outside (grey stage) and inside (cut-away), its price or free,\n" +
"                  export the prices alone for an AI chat, load the answer back, write them to sidney_plots.json\n" +
"<b>Photo</b>          F5: photo mode · fly as usual · Space takes a photo (Reports/Sidney/TownPlanner/Photos) · Tab hides the bar · - / = lens\n\n" +
"Nothing here changes the game: the town is drawn with your plan on top, and files go to Reports/Sidney/TownPlanner.\n" +
"Collisions, navigation and NPC paths still follow the original town while you plan.\n\n" +
"F1 closes this help.";
            var st = new GUIStyle(wrap) { richText = true, fontSize = 12 };
            GUI.Label(new Rect(r.x + 14, r.y + 12, r.width - 28, r.height - 24), t, st);
        }
    }
}
