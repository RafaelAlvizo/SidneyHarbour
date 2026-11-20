using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Town Planner developer tools for testing the game itself: go to places, put the character anywhere,
    /// residents and their schedules, start any minigame, dev-save cheats, a performance overlay, an accessibility
    /// preview and a photo mode.  Everything here works on the planner's own save (-sidneySaveDir) and is never part
    /// of a proposal.</summary>
    public sealed partial class SidPlanner
    {
        static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

        // ================================================================== places
        public static IEnumerable<(string name, Vector3 pos)> Places()
        {
            yield return ("Town centre", TownCentre);
            foreach (var kv in SidSpots.Anchors) yield return (char.ToUpperInvariant(kv.Key[0]) + kv.Key.Substring(1), kv.Value);
            var ctx = SidHousing.I ? SidHousing.I.HouseContext : null;
            if (ctx != null) yield return ("Your house", ctx.entrance.pos);
        }

        /// <summary>Fly the planning camera to a place (top view: centre it).</summary>
        public void GoTo(Vector3 p, string label = null)
        {
            if (CurrentView == View.Character || CurrentView == View.Showroom) EnterPlanning(View.Fly);
            if (CurrentView == View.Top) { topCenter = new Vector3(p.x, 0, p.z); topSize = Mathf.Min(topSize, 60); }
            else { flyPitch = 35; flyPos = p - Quaternion.Euler(flyPitch, flyYaw, 0) * Vector3.forward * 55; }
            Status("Camera at " + (label ?? p.ToString("F0")) + ". J puts the character where the mouse points.", 4);
        }

        /// <summary>Put the character on the ground at a point (J: under the mouse).</summary>
        public void PlaceCharacter(Vector3 at)
        {
            var pl = SidPlayer.I; if (!pl) return;
            pl.gameObject.SetActive(true);
            pl.Teleport(at + Vector3.up * 0.05f, flyYaw);
            foreach (var r in pl.GetComponentsInChildren<Renderer>(true)) SetHidden(r, BitPlayer, false);
            PlayerSpawned = true; pl.frozen = CurrentView != View.Character;
            Status("Character placed at (" + at.x.ToString("F1", Ci) + ", " + at.z.ToString("F1", Ci) + "). F2 plays from there.", 4);
        }

        // ================================================================== residents
        public static string SlotText(SidSlot s) => s == null ? "-" : s.act + (string.IsNullOrEmpty(s.spot) ? "" : " @ " + s.spot) + " from " + HourText(s.from);
        static string HourText(float h) { int m = Mathf.RoundToInt(h * 60); return (m / 60 % 24).ToString("00") + ":" + (m % 60).ToString("00"); }
        public static SidSlot NextSlot(SidNPC n)
        {
            var s = SidSave.State; bool weekend = (s.day - 1) % 7 >= 5;
            var list = weekend && n.person.weekend != null ? n.person.weekend : n.person.day;
            if (list == null || list.Length == 0) return null;
            float h = s.Hours % 24f;
            return list.FirstOrDefault(x => x.from > h) ?? list[0];
        }
        bool showPeopleLabels; string expandedNpc; Vector2 peopleScroll;

        void PeopleList(Rect r)
        {
            float y = r.y;
            var all = SidNPC.All.Where(n => n && n.person != null).OrderBy(n => n.person.name, StringComparer.OrdinalIgnoreCase).ToList();
            var s = SidSave.State;
            GUI.Label(new Rect(r.x, y, r.width, 18), all.Count + " residents · " + s.DayName + " " + s.Clock + ((s.day - 1) % 7 >= 5 ? " (weekend schedule)" : ""), small); y += 18;
            showPeopleLabels = GUI.Toggle(new Rect(r.x, y, r.width, 18), showPeopleLabels, " names and what they are doing, over their heads", tog); y += 20;
            var view = new Rect(r.x, y, r.width, r.yMax - y);
            float h = 0; foreach (var n in all) h += n.castId == expandedNpc ? 22 + 16 * ((n.person.day?.Length ?? 0) + (n.person.weekend?.Length ?? 0) + 2) : 40;
            peopleScroll = GUI.BeginScrollView(view, peopleScroll, new Rect(0, 0, view.width - 16, h));
            float py = 0, w = view.width - 16;
            foreach (var n in all)
            {
                var cur = n.CurrentSlot(); var next = NextSlot(n);
                string where = n.atHome ? "at home" : n.InsideStore ? "in the shop" : "out (" + n.transform.position.x.ToString("0", Ci) + ", " + n.transform.position.z.ToString("0", Ci) + ")";
                GUI.Label(new Rect(0, py, w - 96, 18), n.person.name + (string.IsNullOrEmpty(n.person.role) ? "" : " · " + n.person.role), small);
                if (GUI.Button(new Rect(w - 94, py, 44, 18), "Go", chip)) GoTo(n.transform.position, n.person.name);
                if (GUI.Button(new Rect(w - 48, py, 48, 18), n.castId == expandedNpc ? "Less" : "Day", chip)) expandedNpc = n.castId == expandedNpc ? null : n.castId;
                GUI.Label(new Rect(8, py + 18, w - 8, 18), "now " + SlotText(cur) + " · " + where + " · next " + (next != null ? next.act + " " + HourText(next.from) : "-"), small);
                py += 40;
                if (n.castId == expandedNpc)
                {
                    GUI.Label(new Rect(8, py, w, 16), "Weekdays", title); py += 16;
                    foreach (var sl in n.person.day ?? new SidSlot[0]) { GUI.Label(new Rect(16, py, w, 16), SlotText(sl), sl == cur ? warn : small); py += 16; }
                    if (n.person.weekend != null) { GUI.Label(new Rect(8, py, w, 16), "Weekend", title); py += 16; foreach (var sl in n.person.weekend) { GUI.Label(new Rect(16, py, w, 16), SlotText(sl), sl == cur ? warn : small); py += 16; } }
                    py += 6;
                }
            }
            GUI.EndScrollView();
        }

        void PeopleLabels()
        {
            if (!showPeopleLabels || !cam) return;
            foreach (var n in SidNPC.All)
            {
                if (!n || n.person == null || !n.gameObject.activeInHierarchy) continue;
                var p = n.transform.position + Vector3.up * 2.1f;
                var sp = cam.WorldToScreenPoint(p); if (sp.z <= 0 || sp.z > 250) continue;
                var cur = n.CurrentSlot();
                string t = n.person.first ?? n.person.name; t += " · " + cur.act + (string.IsNullOrEmpty(cur.spot) ? "" : " @ " + cur.spot);
                var size = small.CalcSize(new GUIContent(t));
                var rr = new Rect(sp.x / uiScale - size.x / 2, (Screen.height - sp.y) / uiScale - size.y, size.x + 6, size.y);
                GUI.Box(rr, GUIContent.none, panel); GUI.Label(rr, t, small);
            }
        }

        // ================================================================== minigames
        public static readonly string[] Minigames = { "Quilting", "Café", "Florist", "Dishes", "Fishing", "Decorate home" };
        public string MinigameStatus { get; private set; }
        public void PlayMinigame(string which) => StartCoroutine(MinigameRoutine(which));

        IEnumerator MinigameRoutine(string which)
        {
            MinigameStatus = null;
            if (SidMini.Active) SidMini.Active.Quit();
            EnterCharacter();
            yield return null; yield return null;
            var s = SidSave.State; var g = SidGame.I;
            if (!g || g.Mode != SidGame.GameMode.Play) { MinigameStatus = "The game is busy (" + (g ? g.Mode.ToString() : "no game") + ")"; Status(MinigameStatus, 4); yield break; }
            try
            {
                switch (which)
                {
                    case "Quilting": foreach (var f in new[] { "fabric_sea", "fabric_navy", "fabric_cream", "fabric_rose" }) s.Add(f, 2); s.Add("thread", 2); s.Add("batting", 1); SidQuilt.Open(); break;
                    case "Café": SidCafe.Open(); break;
                    case "Florist": SidFlowers.Open(); break;
                    case "Dishes": SidDishes.Open(); break;
                }
            }
            catch (Exception e) { MinigameStatus = which + " failed: " + e.Message; Debug.LogException(e); Status(MinigameStatus, 6); yield break; }
            if (which == "Fishing")
            {
                var spot = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Fishing);
                if (!spot) { MinigameStatus = "No fishing spot in this town."; Status(MinigameStatus, 4); yield break; }
                SidPlayer.I.Teleport(spot.transform.position - Vector3.right * 0.5f, 90);
                yield return new WaitForSecondsRealtime(0.8f);
                SidFishing.Open(spot);
            }
            else if (which == "Decorate home")
            {
                var ctx = SidHousing.I ? SidHousing.I.HouseContext : null;
                if (ctx == null) { MinigameStatus = "You have no house in this town state (settle the town first)."; Status(MinigameStatus, 5); yield break; }
                g.PlaceAt(ctx.entrance);
                yield return new WaitForSecondsRealtime(0.6f);
                SidHome.Enter();
            }
            MinigameStatus = which + " started";
            Status(which + ": playing as the character. Close it as usual; F2 returns to planning.", 6);
        }

        // ================================================================== dev-save cheats (the planner's own save only)
        public void CheatCoins(int n) { SidSave.State.coins += n; Status("+" + n + " coins (dev save): " + SidSave.State.coins + ".", 3); }
        public int CheatAllFurniture()
        {
            int n = 0; foreach (var it in SidCatalog.Items.Values.Where(i => i.furniture)) { SidSave.State.Add(it.id, 1); n++; }
            Status("Added one of every furniture item (" + n + ") to the dev save.", 4); return n;
        }
        public void CheatSupplies()
        {
            var s = SidSave.State;
            foreach (var id in SidCatalog.Items.Keys.Where(k => k.StartsWith("fabric_") || k.StartsWith("seeds_"))) s.Add(id, 5);
            s.Add("thread", 5); s.Add("batting", 3);
            Status("Fabrics, thread, batting and seeds added (dev save).", 3);
        }
        public void CheatFriends() { foreach (var p in SidCast.People) { var f = SidSave.State.Friend(p.id); f.points = 1000; f.met = true; } Status("Every resident is a best friend (dev save).", 3); }
        public void CheatGrowGarden() { try { SidGarden.GrowAll(); SidHomeGarden.Nights(1, false); Status("Garden grown.", 3); } catch (Exception e) { Status("Could not grow the garden: " + e.Message, 4); } }

        // ================================================================== performance overlay (F9)
        public bool ShowStats;
        public float StatsFps => statsFps;
        public bool VisionSupported => visionFx && visionFx.Supported;
        float statsT, statsFps, statsMinFps = 999, statsMs; int statsFrames; float statsWorst;
        void UpdateStats()
        {
            float dt = Time.unscaledDeltaTime; statsFrames++; statsT += dt; statsWorst = Mathf.Max(statsWorst, dt);
            if (statsT >= 0.5f) { statsFps = statsFrames / statsT; statsMs = statsT / statsFrames * 1000; statsMinFps = 1f / Mathf.Max(1e-4f, statsWorst); statsT = 0; statsFrames = 0; statsWorst = 0; }
        }
        void StatsOverlay(float W)
        {
            if (!ShowStats) return;
            long mem = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
            int walkersOut = walkers.Count(w => w && w.gameObject.activeInHierarchy);
            string t = "FPS " + statsFps.ToString("0", Ci) + " (slowest frame " + statsMinFps.ToString("0", Ci) + ") · " + statsMs.ToString("0.0", Ci) + " ms\n"
                + "memory " + mem + " MB · townsfolk awake " + walkersOut + "/" + walkers.Count + " · cars " + TrafficCount + " · residents " + SidNPC.All.Count + "\n"
                + Screen.width + "×" + Screen.height + " · quality " + QualitySettings.names[QualitySettings.GetQualityLevel()] + " · vsync " + QualitySettings.vSyncCount + " · time ×" + Time.timeScale.ToString("0.##", Ci);
            var size = small.CalcHeight(new GUIContent(t), 330);
            var r = Panel(new Rect(W - 346, CurrentView == View.Character || photoMode ? 8 : 40, 340, size + 12));
            GUI.Label(new Rect(r.x + 6, r.y + 5, 330, size), t, wrap);
        }

        // ================================================================== accessibility preview
        public static readonly string[] VisionModes = { "Normal", "Protanopia (no red)", "Deuteranopia (no green)", "Tritanopia (no blue)", "Greyscale", "Low vision (blur)", "Older eyes (haze)" };
        public int VisionMode { get; private set; }
        SidPlannerVisionFx visionFx;
        public void SetVision(int mode)
        {
            VisionMode = Mathf.Clamp(mode, 0, VisionModes.Length - 1);
            if (!cam) return;
            if (!visionFx) visionFx = cam.GetComponent<SidPlannerVisionFx>() ?? cam.gameObject.AddComponent<SidPlannerVisionFx>();
            visionFx.Mode = VisionMode;
            if (VisionMode > 0 && !visionFx.Supported) Status("The vision filter shader is missing from this build.", 5);
        }
        public void SetTextScale(float s)
        {
            SidSave.Settings.textScale = Mathf.Clamp(s, 0.8f, 1.6f);
            SidGame.ApplySettings();
            Status("Game text size ×" + SidSave.Settings.textScale.ToString("0.0#", Ci) + " (dev settings): windows opened from now on use it.", 4);
        }

        // ================================================================== photo mode (F5)
        bool photoMode, photoUI = true, photoGrid = true, photoCapturing; float photoFov = 55; public string LastPhoto;
        public bool PhotoMode => photoMode;
        public void SetPhotoMode(bool on)
        {
            if (on == photoMode) return;
            if (on)
            {
                if (CurrentView != View.Fly) EnterPlanning(View.Fly);
                photoMode = true; photoFov = camFov; help = false; loadMenu = false;
                Status("Photo mode: fly as usual · Space takes a photo · Tab hides this bar · Esc or F5 leaves.", 6);
            }
            else { photoMode = false; if (cam) cam.fieldOfView = camFov; }
        }
        public static string PhotosDir { get { var d = Path.Combine(SidPlannerIO.Folder, "Photos"); Directory.CreateDirectory(d); return d; } }
        public void TakePhoto(int superSize = 2) => StartCoroutine(PhotoRoutine(superSize));
        IEnumerator PhotoRoutine(int superSize)
        {
            photoCapturing = true;
            yield return null;
            string path = Path.Combine(PhotosDir, "photo-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
            ScreenCapture.CaptureScreenshot(path, Mathf.Clamp(superSize, 1, 4));
            yield return null; yield return null;
            photoCapturing = false; LastPhoto = path;
            Status("Photo saved: " + path, 6);
            Debug.Log("TOWN_PLANNER photo " + path);
        }

        void PhotoHotkeys()
        {
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.F12)) TakePhoto();
            if (Input.GetKeyDown(KeyCode.Tab)) photoUI = !photoUI;
            if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) photoFov = Mathf.Clamp(photoFov + 5, 15, 100);
            if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) photoFov = Mathf.Clamp(photoFov - 5, 15, 100);
            if (Input.GetKeyDown(KeyCode.P)) SetPaused(!Paused);
        }

        void PhotoGUI(float W, float H)
        {
            if (photoGrid && photoUI)
            {
                var c = GUI.color; GUI.color = new Color(1, 1, 1, 0.35f);
                for (int i = 1; i < 3; i++) { GUI.DrawTexture(new Rect(W * i / 3f, 0, 1, H), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(0, H * i / 3f, W, 1), Texture2D.whiteTexture); }
                GUI.color = c;
            }
            if (!photoUI) return;
            var r = Panel(new Rect(W / 2 - 430, H - 64, 860, 56));
            float x = r.x + 10, y = r.y + 6;
            GUI.Label(new Rect(x, y, 90, 18), "PHOTO MODE", title);
            GUI.Label(new Rect(x, y + 24, 90, 18), "Tab hides", small); x += 92;
            GUI.Label(new Rect(x, y, 140, 18), "Lens " + photoFov.ToString("0", Ci) + "° (- / =)", small);
            photoFov = GUI.HorizontalSlider(new Rect(x, y + 26, 130, 16), photoFov, 15, 100); x += 142;
            GUI.Label(new Rect(x, y, 120, 18), "Time " + HourText(hourSlider), small);
            float hs = GUI.HorizontalSlider(new Rect(x, y + 26, 120, 16), hourSlider, 5, 23); if (Mathf.Abs(hs - hourSlider) > 0.01f) { hourSlider = hs; SetHour(hs); } x += 132;
            if (GUI.Button(new Rect(x, y, 56, 20), "Sunny")) SetWeather(1); if (GUI.Button(new Rect(x, y + 24, 56, 20), "Rain")) SetWeather(2); x += 60;
            bool folk = !IsLayerHidden(TownsfolkLayer) || !IsLayerHidden(ResidentsLayer);
            bool nf = GUI.Toggle(new Rect(x, y, 110, 18), folk, " people", tog); if (nf != folk) { SetLayer(TownsfolkLayer, !nf); SetLayer(ResidentsLayer, !nf); }
            bool cars = !IsLayerHidden(TrafficLayer); bool nc = GUI.Toggle(new Rect(x, y + 22, 110, 18), cars, " traffic", tog); if (nc != cars) SetLayer(TrafficLayer, !nc); x += 80;
            photoGrid = GUI.Toggle(new Rect(x, y, 90, 18), photoGrid, " thirds grid", tog);
            bool pz = GUI.Toggle(new Rect(x, y + 22, 90, 18), Paused, " freeze", tog); if (pz != Paused) SetPaused(pz); x += 96;
            if (GUI.Button(new Rect(x, y, 130, 42), "Take photo (Space)")) TakePhoto(); x += 136;
            if (GUI.Button(new Rect(x, y, 64, 42), "Exit")) SetPhotoMode(false);
        }

        // ================================================================== the Dev tab: tools section
        int visionPick; float textScaleSlider = -1;
        float DevTools(float y, float w)
        {
            void Head(string s) { GUI.Label(new Rect(0, y, w, 18), s, title); y += 20; }
            void Text(string s, GUIStyle st = null, float h = 18) { GUI.Label(new Rect(0, y, w, h), s, st ?? small); y += h; }

            Head("Go to");
            int col = 0;
            foreach (var (n, p) in Places())
            {
                if (GUI.Button(new Rect(col * (w / 3), y, w / 3 - 2, 20), n, chip)) GoTo(p, n);
                if (++col == 3) { col = 0; y += 22; }
            }
            if (col != 0) y += 22;
            Text("J puts the character where the mouse points (then F2 to play).", wrap, 30);

            Head("Play a minigame");
            col = 0;
            foreach (var m in Minigames)
            {
                if (GUI.Button(new Rect(col * (w / 3), y, w / 3 - 2, 22), m)) PlayMinigame(m);
                if (++col == 3) { col = 0; y += 24; }
            }
            if (col != 0) y += 24;
            Text("Starts it as the character, with the supplies it needs. F2 returns here afterwards.", wrap, 30);

            Head("Dev save (this planner's own save only)");
            Text(SidSave.State.coins + " coins · day " + SidSave.State.day + " · " + SidSave.State.inventory.Count + " kinds of items");
            if (GUI.Button(new Rect(0, y, w / 3 - 2, 22), "+1000 coins")) CheatCoins(1000);
            if (GUI.Button(new Rect(w / 3, y, w / 3 - 2, 22), "All furniture")) CheatAllFurniture();
            if (GUI.Button(new Rect(2 * w / 3, y, w / 3, 22), "Supplies")) CheatSupplies(); y += 24;
            if (GUI.Button(new Rect(0, y, w / 2 - 2, 22), "Best friends with all")) CheatFriends();
            if (GUI.Button(new Rect(w / 2, y, w / 2, 22), "Grow the garden")) CheatGrowGarden(); y += 28;

            Head("Accessibility preview");
            Text("How the game reads for older eyes and colour vision. View only; the text size is the dev save's setting.", wrap, 30);
            int nv = GUI.SelectionGrid(new Rect(0, y, w, 66), VisionMode, VisionModes.Select(v => new GUIContent(v)).ToArray(), 2, chip);
            if (nv != VisionMode) SetVision(nv); y += 70;
            if (textScaleSlider < 0) textScaleSlider = SidSave.Settings.textScale;
            Text("Game text size ×" + textScaleSlider.ToString("0.0#", Ci));
            float ts = GUI.HorizontalSlider(new Rect(0, y, w - 60, 16), textScaleSlider, 0.8f, 1.6f);
            if (GUI.Button(new Rect(w - 56, y - 2, 56, 18), "Apply")) SetTextScale(textScaleSlider);
            textScaleSlider = Mathf.Round(ts * 20) / 20f; y += 20;
            bool rm = GUI.Toggle(new Rect(0, y, w, 18), SidSave.Settings.reduceMotion, " reduce motion (game setting)", tog); if (rm != SidSave.Settings.reduceMotion) SidSave.Settings.reduceMotion = rm; y += 20;
            Text("Look at windows and the HUD in character mode (F2).", small); y += 4;

            Head("Overlays and photos");
            ShowStats = GUI.Toggle(new Rect(0, y, w, 18), ShowStats, " performance overlay (F9)", tog); y += 20;
            if (GUI.Button(new Rect(0, y, w / 2 - 2, 22), "Photo mode (F5)")) SetPhotoMode(true);
            if (GUI.Button(new Rect(w / 2, y, w / 2, 22), "Asset showroom (F4)")) EnterShowroom(); y += 26;
            if (!string.IsNullOrEmpty(LastPhoto)) { Text("Last photo: " + Path.GetFileName(LastPhoto), small); }
            Text("Photos: Reports/Sidney/TownPlanner/Photos", small);
            return y;
        }
    }
}
