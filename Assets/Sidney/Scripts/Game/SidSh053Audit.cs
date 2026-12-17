using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance checks for SH-053 (-sidneySh053Audit folder, with an isolated -sidneySaveDir and
    /// -sidneyClickMove for the players' own camera): the one jazz soundtrack that plays on through doors, the soft
    /// sounds in the bells' place, the turn arrows that belong to Town view alone, a kit cottage shown one room per
    /// view, the water's sound, no swimming instructions on the HUD, "Go to Shore" (there only while you swim, on the
    /// line of the Town view button; it sets off at once, finds the nearest ledge, swims there and climbs out; a key
    /// gives the controls back), and the floating deck beside the wharf (solid: walked on, not swum under, reached by
    /// its gangway).  Writes checks.txt and pictures to the folder, then quits (exit code 0 = pass).</summary>
    public sealed class SidSh053Audit : MonoBehaviour
    {
        const string Cottage = "primrose";
        readonly List<string> lines = new List<string>();
        string folder;
        int failures, errors;
        SidGame Game => SidGame.I;
        SidHousing Housing => SidHousing.I;
        SidPlayer Player => SidPlayer.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneySh053Audit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("SH-053 checks").AddComponent<SidSh053Audit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneySh053Audit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Guarded());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message + (type == LogType.Exception ? " " + stack.Split('\n').FirstOrDefault() : ""));
        }
        void Write(string line) { lines.Add(line); try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Info(string label) => Write("INFO " + label);
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(900); Check(false, "finished within fifteen minutes"); Finish(); }
        void Finish()
        {
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 && errors == 0 ? 0 : 1);
#endif
        }
        /// <summary>A step that throws must not leave the run hanging in Play Mode: it is written down and the run ends.</summary>
        IEnumerator Guarded()
        {
            var run = Run();
            while (true)
            {
                object step;
                try { if (!run.MoveNext()) break; step = run.Current; }
                catch (System.Exception e) { errors++; Write("ERROR the checks stopped: " + e.GetType().Name + " " + e.Message + " " + (e.StackTrace ?? "").Split('\n').FirstOrDefault()); break; }
                yield return step;
            }
            Finish();
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(1.0f);
            var cam = SidCamera.I.cam;
            var previous = cam.targetTexture; var active = RenderTexture.active;
            int w = Mathf.Max(640, Screen.width), h = Mathf.Max(400, Screen.height);
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply();
            cam.targetTexture = previous; RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG()); Destroy(t);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            // ---- sounds: the cosy one in the bell's place, the swimming ones, the one soundtrack
            Check(!Resources.Load<AudioClip>("Audio/bell"), "the bell is gone from the game");
            Check(SidAudio.Clip(SidAudio.Done), "the cosy completion sound is in (" + SidAudio.Done + ")");
            Check(SidAudio.Clip("swim_loop") && SidAudio.Clip("swim_enter") && !Resources.Load<AudioClip>("Audio/swim_stroke_0"), "the water's sounds are in (the loop of strokes, slipping in), the old strokes are gone");
            // the sounds that were glockenspiel notes (1 kHz to 2 kHz): low and round now
            foreach (var name in new[] { "ui_chime", "chime_soft", "phone", "coin" })
            {
                float pitch = Pitch(SidAudio.Clip(name));
                if (pitch < 0) Info(name + ": its samples cannot be read here");
                else Check(pitch > 150 && pitch < 800, name + " is a low, soft note now (about " + pitch.ToString("F0") + " Hz; the bell rang at 1000 Hz and more)");
            }
            var theme = SidAudio.Clip(SidAudio.Theme);
            Check(theme && theme.length > 300, "the jazz theme is in, and long (" + (theme ? theme.length.ToString("F0") + " s" : "missing") + ")");
            var sources = SidAudio.I.GetComponents<AudioSource>();
            Check(sources.Count(s => s.clip && s.clip.name.StartsWith("music_")) == 1, "one music source, one tune (" + string.Join(", ", sources.Where(s => s.clip && s.clip.name.StartsWith("music_")).Select(s => s.clip.name)) + ")");
            Check(SidAudio.I.MusicPlaying, "the soundtrack already plays before a game starts");

            Game.NewGame("SH-053 test", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing, 150);      // (a slow machine takes its time over the first frames of the town)
            Check(Playing, "a fresh adventure starts");
            if (!Playing) yield break;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 660;
            yield return new WaitForSecondsRealtime(2);
            if (SidTutorial.Busy) { SidTutorial.Abandon(); yield return null; Info("the guided tour was put away"); }
            yield return Arrows();
            yield return Local();
            Check(SidAudio.I.MusicPlaying && sources.Count(s => s.isPlaying && s.clip && s.clip.name.StartsWith("music_")) == 1, "in town: the theme plays, and nothing else over it");

            // ---- a kit cottage: one room per view
            // (a new life may already have been given a home: that one is used if it is a kit cottage)
            var lot = Housing.Mine != null ? Housing.Mine.plot : Housing.Plot("R_-36760_-13000");
            if (Housing.Mine != null) Info("the new life already has a home: " + Housing.Mine.type.id + " on " + lot.id + " (" + lot.InteriorKind + ")");
            else if (lot == null || !lot.types.Contains(Cottage) || !Housing.IsFree(lot.id))
                lot = Housing.plots.FirstOrDefault(p => p != null && p.types.Contains(Cottage) && Housing.IsFree(p.id));
            if (lot == null)
            {
                var st = SidSave.State;
                Info("no free lot: " + Housing.plots.Count + " lots, " + Housing.plots.Count(p => p != null && p.types.Contains(Cottage)) + " offer it; neighbourhood " + Housing.Neighborhood
                    + ", populated " + st.neighborhoodPopulated + ", houses " + st.houses.Count + ", neighbours " + st.neighbors.Count + ", tutorial " + SidTutorial.Active + ", building " + Housing.Building
                    + "; " + string.Join(", ", Housing.plots.Where(p => p != null).GroupBy(p => Housing.Availability(p.id)).Select(g => g.Key + " " + g.Count()))
                    + "; frames " + Housing.plots.Count(p => p != null && p.frame && p.arrive) + ", neighbourhood-only " + Housing.plots.Count(p => p != null && p.neighborhoodOnly));
            }
            Check(lot != null, "a free lot offers the " + Cottage + " cottage" + (lot != null ? " (" + lot.id + ")" : ""));
            if (lot != null && (Housing.Mine != null || Housing.TestClaim(lot.id, Cottage)))
            {
                yield return Until(() => Housing.Mine != null && !Housing.Building);
                yield return new WaitForSecondsRealtime(1);
                var home = Housing.Mine;
                Check(home != null && lot.InteriorKind == SidPlotInterior.Cottage, "the cottage stands on " + lot.label + ", with the kit cottages' shared plan");
                float musicAt = SidAudio.I.MusicTime;
                Check(Housing.TestEnter(), "the front door opens");
                yield return Until(() => Playing && Housing.InsideHouse, 8);
                yield return new WaitForSecondsRealtime(1);
                Check(Housing.InsideHouse, "inside the cottage");
                yield return Chores();
                yield return HomeArrows();
                float musicIn = SidAudio.I.MusicTime;
                Check(SidAudio.I.MusicPlaying && (musicIn > musicAt || musicIn < 1f), "the soundtrack plays on through the front door (" + musicAt.ToString("F1") + " s -> " + musicIn.ToString("F1") + " s)");
                var f = lot.frame; var view = f.GetComponent<SidRoomView>(); var layout = f.GetComponent<SidInteriorLayout>();
                Check(view && view.isActiveAndEnabled && view.Current == 0, "the cottage is shown room by room, starting in the living room (" + (view ? view.CurrentName : "no view") + ")");
                if (view)
                {
                    var garden = f.Find("Garden") ? f.Find("Garden").GetComponent<Renderer>() : null;
                    Check(!garden || garden.forceRenderingOff, "the garden round the walls is not drawn");
                    for (int room = 0; room < layout.rooms.Count; room++)
                    {
                        var r = layout.rooms[room];
                        var at = f.TransformPoint(new Vector3(r.center.x, 0.05f, r.center.y));
                        // (walk in the game's own way: a spot in the room, found clear of furniture)
                        if (!Player.Navigation.FindStanding(at, at.y, at, null, out var feet)) feet = at;
                        Game.PlaceAt(new SidSpawn { pos = feet, yaw = f.eulerAngles.y, room = lot.room, interior = true });
                        yield return new WaitForSecondsRealtime(1.2f);
                        Check(view.Current == room, "standing in the " + layout.roomNames[room].ToLowerInvariant() + " shows it (" + view.CurrentName + ")");
                        ShowsOnly(view, room);
                        yield return Shot("0" + (room + 1) + "-cottage-" + layout.roomNames[room].ToLowerInvariant().Replace(' ', '-'));
                    }
                }
                Check(Housing.TestExit(), "and back out");
                yield return Until(() => Playing && !Housing.InsideHouse, 8);
                yield return new WaitForSecondsRealtime(1);
                Check(SidAudio.I.MusicPlaying, "the soundtrack plays on out of the door");
                yield return new WaitForSecondsRealtime(0.6f);
                Check(SidPhoneScreen.ChoresCanOpen == (SidChores.TodayCount > SidChores.DoneCount) && !SidPhoneScreen.ChoresOpen, "out of the house the quest card is still a button while chores are left, and no list hangs under it");
                Check(!SidLocationView.CanTurn && new[] { "View controls/Button Turn left", "View controls/Button Turn right" }.All(n => !SidHUD.I.transform.Find(n).gameObject.activeInHierarchy)
                    && SidHUD.I.viewButton.gameObject.activeInHierarchy, "out of the house: the arrows are gone again and Town view is back");
            }
            else Check(false, "the cottage is built");

            // ---- swimming: no instructions, the button, the way to the shore
            float sea = SidWorld.I.seaY; var area = SidWorld.I.NavigationArea;
            var hud = SidHUD.I; var button = hud ? hud.ShoreButton : null;
            yield return null; yield return null;
            Check(button && !button.gameObject.activeSelf, "on land there is no \"Go to Shore\" button");
            var starts = new List<Vector3> { new Vector3(100, sea - SidPlayer.SwimDepth, 0) };
            // (and from far out, towards the edge of the harbour: once the moment you land in the water there, once after a few seconds' swimming)
            var far = new Vector3(Mathf.Lerp(100, area.Bounds.xMax - 6, 0.7f), sea - SidPlayer.SwimDepth, 0);
            if (area.WaterAt(far)) starts.Add(far);
            if (area.WaterAt(far + new Vector3(0, 0, 40))) starts.Add(far + new Vector3(0, 0, 40));
            int trip = 0;
            foreach (var start in starts)
            {
                trip++;
                Player.Teleport(start, 90); Physics.SyncTransforms();
                typeof(SidPlayer).GetMethod("SetSwimming", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(Player, new object[] { true });
                yield return null; yield return null;
                Check(Player.Swimming, "trip " + trip + ": swimming at " + start.ToString("F0"));
                if (!Player.Swimming) continue;
                if (trip >= 3)
                {
                    // swim about for a while first, as a player does: the sea round the swimmer is looked over meanwhile
                    SidPlayer.TestInput = new Vector3(0, 0, 1);
                    yield return new WaitForSecondsRealtime(3);
                    SidPlayer.TestInput = Vector3.zero;
                    yield return Until(() => Player.Shore.Ready, 20);
                    Info("trip 3: after swimming about, " + Player.Shore.Remembered + " stretches of sea are known; the look-ahead has an answer: " + Player.Shore.Ready);
                }
                else yield return new WaitForSecondsRealtime(0.3f);
                Check(button.gameObject.activeInHierarchy, "trip " + trip + ": \"Go to Shore\" shows while swimming");
                if (trip == 1)
                {
                    // bottom centre, on the line of the Town view button
                    var b = (RectTransform)button.transform; var v = (RectTransform)hud.viewButton.transform;
                    var corners = new Vector3[4]; b.GetWorldCorners(corners); var bc = (corners[0] + corners[2]) / 2; float bottom = corners[0].y;
                    v.GetWorldCorners(corners); var vc = (corners[0] + corners[2]) / 2;
                    Check(hud.viewButton.gameObject.activeInHierarchy && Mathf.Abs(bc.y - vc.y) < 2f && Mathf.Abs(bottom - corners[0].y) < 2f, "\"Go to Shore\" stands on the line of the Town view button (its middle at " + bc.y.ToString("F0") + ", Town view's at " + vc.y.ToString("F0") + ")");
                    Check(Mathf.Abs(bc.x - Screen.width / 2f) < 2f && bc.x < vc.x, "and in the middle of the bottom of the screen (x " + bc.x.ToString("F0") + " of " + Screen.width + ")");
                    var pillRect = hud.transform.Find("Prompt") as RectTransform;
                    Check(pillRect && pillRect.anchoredPosition.y >= b.anchoredPosition.y + b.sizeDelta.y, "clear of the place the prompt pill takes");
                }
                var pill = hud.transform.Find("Prompt");
                var texts = hud.GetComponentsInChildren<UnityEngine.UI.Text>(false).Select(t => t.text).Where(t => t.Contains("Swimming") || t.Contains("climb out")).ToList();
                Check((!pill || !pill.gameObject.activeSelf) && texts.Count == 0, "trip " + trip + ": no swimming instructions on the screen" + (texts.Count > 0 ? ": " + string.Join(" | ", texts) : ""));
                if (trip == 1)
                {
                    // the keys take the controls back
                    button.onClick.Invoke();
                    Check(Player.Shore.Active, "pressing it starts the way to the shore");
                    yield return null;
                    SidPlayer.TestInput = new Vector3(0, 0, 1);
                    yield return null; yield return null;
                    Check(!Player.Shore.Active && Player.Swimming, "a movement key gives the controls back");
                    SidPlayer.TestInput = Vector3.zero;
                    yield return null;
                }
                var from = Player.transform.position;
                float click = Time.realtimeSinceStartup;
                button.onClick.Invoke();
                float clickMs = (Time.realtimeSinceStartup - click) * 1000f;
                Check(Player.Shore.Active, "trip " + trip + ": \"Go to Shore\" is on its way");
                bool atOnce = !Player.Shore.Searching;
                float t0 = Time.time, real0 = Time.realtimeSinceStartup; float swum = 0; var last = from; float loudest = 0, movingAt = -1, routeAt = atOnce ? 0 : -1;
                while (Player.Swimming && Player.Shore.Active && Time.realtimeSinceStartup - real0 < 240)
                {
                    yield return null;
                    swum += Vector3.ProjectOnPlane(Player.transform.position - last, Vector3.up).magnitude; last = Player.transform.position;
                    loudest = Mathf.Max(loudest, SidAudio.I.SwimLevel);
                    if (movingAt < 0 && swum > 0.15f) movingAt = Time.realtimeSinceStartup - real0;
                    if (routeAt < 0 && !Player.Shore.Searching) routeAt = Time.realtimeSinceStartup - real0;
                }
                var p = Player.transform.position;
                Info("trip " + trip + ": the click took " + clickMs.ToString("F1") + " ms; the route was there " + (atOnce ? "in the same frame" : routeAt.ToString("F2") + " s later (" + Player.Shore.FramesToRoute + " frames)")
                    + "; its search looked over " + Player.Shore.SearchCells + " stretches of water in " + Player.Shore.SearchMs.ToString("F0") + " ms; the swimmer was under way after " + movingAt.ToString("F2") + " s");
                Check(movingAt >= 0 && movingAt < 0.6f, "trip " + trip + ": the swimmer sets off at once (" + movingAt.ToString("F2") + " s after the click)");
                // (counted in frames: a busy machine draws slowly, and that is not the search's doing)
                if (trip != 2) Check(atOnce || (routeAt >= 0 && Player.Shore.FramesToRoute <= 4), "trip " + trip + ": the way to the shore is known in the frame of the click, or within a few");
                Info("trip " + trip + ": swam " + swum.ToString("F1") + " m in " + (Time.time - t0).ToString("F1") + " s of game time, out at " + p.ToString("F1") + " (landing " + Player.Shore.Landing.ToString("F1") + ")");
                Check(!Player.Swimming && !Player.Shore.Active, "trip " + trip + ": it reaches a shore and climbs out");
                Check(p.y > sea && area.Contains(p) && !area.WaterAt(p) || Player.Navigation.Floor(p, p.y, out _), "trip " + trip + ": standing on dry land inside the town");
                Check(Vector3.ProjectOnPlane(p - Player.Shore.Landing, Vector3.up).magnitude < 1.5f, "trip " + trip + ": where the route said it would land");
                Check(!Player.Navigation.BoatBelow(p) && Player.Navigation.DryLandAbove(p, sea), "trip " + trip + ": on the shore itself, not on a boat");
                yield return null; yield return null;
                Check(!button.gameObject.activeSelf, "trip " + trip + ": the button is gone as soon as you are out");
                yield return new WaitForSecondsRealtime(0.4f);
                Check(!SidAudio.I.SwimPlaying, "trip " + trip + ": no swimming sound rings on after getting out");
                if (trip == 1) Check(loudest > 0.3f || !AudioAvailable, "the water's sound follows the swimmer (level " + loudest.ToString("F2") + ")");
            }
            yield return Deck(sea);
            Check(errors == 0, "no Unity errors or exceptions");
        }

        /// <summary>The side arrows are Town view's: not there walking round the town, there (and working) in Town
        /// view, gone again on the way back.</summary>
        IEnumerator Arrows()
        {
            var hud = SidHUD.I;
            var left = hud.transform.Find("View controls/Button Turn left"); var right = hud.transform.Find("View controls/Button Turn right");
            yield return null; yield return null;
            Check(left && right, "the HUD has its two turn arrows");
            if (!left || !right) yield break;
            Check(hud.viewButton.gameObject.activeInHierarchy, "walking round the town: the Town view button is there");
            Check(!left.gameObject.activeInHierarchy && !right.gameObject.activeInHierarchy, "walking round the town: no turn arrows on the screen");
            hud.viewButton.onClick.Invoke();
            yield return Until(() => SidTownOverview.Active, 10);
            yield return new WaitForSecondsRealtime(2.5f);
            Check(SidTownOverview.Active, "the Town view button opens Town view");
            Check(left.gameObject.activeInHierarchy && right.gameObject.activeInHierarchy, "in Town view: both turn arrows are on the screen");
            var corners = new Vector3[4]; ((RectTransform)left).GetWorldCorners(corners); float lx = corners[0].x; ((RectTransform)right).GetWorldCorners(corners);
            Check(lx < Screen.width * 0.1f && corners[2].x > Screen.width * 0.9f, "one at each side of the screen");
            float yaw = SidTownOverview.Yaw;
            right.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(1.5f);
            Check(Mathf.Abs(Mathf.DeltaAngle(yaw + 45, SidTownOverview.Yaw)) < 3f, "an arrow turns the view of the town (" + Mathf.DeltaAngle(yaw, SidTownOverview.Yaw).ToString("F0") + " degrees)");
            hud.viewButton.onClick.Invoke();
            yield return Until(() => !SidTownOverview.Active && Playing, 15);
            yield return new WaitForSecondsRealtime(1);
            Check(!SidTownOverview.Active && Playing, "\"Back to me\" comes back down to the player");
            Check(!left.gameObject.activeInHierarchy && !right.gameObject.activeInHierarchy, "back in the town: the arrows are gone again");
            // (and a click on one, were it ever shown, would not turn the walking camera)
            float camYaw = SidCamera.I.yaw; right.GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            yield return new WaitForSecondsRealtime(0.6f);
            Check(Mathf.Abs(Mathf.DeltaAngle(camYaw, SidCamera.I.yaw)) < 1f, "the arrows have no hold on the walking camera");
        }

        /// <summary>Inside a shop the room is the whole picture: no Town view button, no street map, no quest card; the
        /// room's Exit, the clock and the Phone button stay.  All of it comes back in the street.</summary>
        IEnumerator Local()
        {
            var store = SidStore.Get(SidStitchery.StoreId);
            var door = store ? SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.target && SidRoom.Of(i.target) == store.room && !SidRoom.Of(i.transform)) : null;
            Check(store && door, "the Stitchery and its street door are there");
            if (!store || !door) yield break;
            var hud = SidHUD.I; var map = hud.transform.Find("Minimap");
            Game.PlaceAt(new SidSpawn { pos = store.outside.position, yaw = store.outside.eulerAngles.y + 180 });
            yield return new WaitForSecondsRealtime(2.5f);
            var card = SidPhoneScreen.Element("Quest");
            Check(!SidHUD.InLocal && hud.viewButton.gameObject.activeInHierarchy && map && map.gameObject.activeInHierarchy && !SidPhoneScreen.QuestAway,
                "on the street: Town view, the street map and the quest card are on the screen");
            // (the till's own guidance is a goal: put one in hand and the card must stay in the shop)
            bool choresLeft = SidChores.TodayCount > SidChores.DoneCount;
            Check(SidPhoneScreen.ChoresCanOpen == choresLeft && SidPhoneScreen.Press("quest") && SidPhoneScreen.ChoresOpen == choresLeft, "on the street the quest card opens the chores list too, while chores are left");
            if (SidPhoneScreen.ChoresOpen) SidPhoneScreen.Press("quest");
            Game.Interact(door);
            yield return Until(() => Player.InInterior && Playing, 8);
            yield return new WaitForSecondsRealtime(1.5f);
            Check(Player.InInterior && SidRoom.Current == store.room && SidHUD.InLocal, "inside the Stitchery");
            Check(!hud.viewButton.gameObject.activeInHierarchy, "in the shop: no Town view button");
            Check(map && !map.gameObject.activeInHierarchy, "in the shop: no street map");
            Info("the quest card would read: " + (SidPhoneScreen.TextOf("Quest text") ?? "(nothing)") + (SidQuests.Current().Has ? " (a goal in hand)" : " (the chores' reminder)"));
            Check(SidPhoneScreen.QuestAway && card != null && card.resolvedStyle.visibility == UnityEngine.UIElements.Visibility.Hidden, "in the shop: the quest card is not on the screen");
            var arrows = new[] { "View controls/Button Turn left", "View controls/Button Turn right" }.Select(n => hud.transform.Find(n)).ToArray();
            Check(arrows.All(a => a && !a.gameObject.activeInHierarchy), "in the shop: no turn arrows");
            var view = FindObjectsByType<SidFixedRoomView>(FindObjectsSortMode.None).FirstOrDefault(v => v && v.Active);
            Check(view && view.ExitButton && view.ExitButton.gameObject.activeInHierarchy, "the shop's own Exit button stays");
            Check(SidPhoneScreen.HudShowing && SidPhoneScreen.ButtonShowing, "and so do the clock and the Phone button");
            yield return PanelShot("06-hud-in-the-shop");
            if (view && view.ExitDoor) Game.Interact(view.ExitDoor); else Game.PlaceAt(new SidSpawn { pos = store.outside.position, yaw = store.outside.eulerAngles.y + 180 });
            yield return Until(() => !Player.InInterior && Playing, 8);
            yield return new WaitForSecondsRealtime(2f);
            Check(!SidHUD.InLocal && hud.viewButton.gameObject.activeInHierarchy && map && map.gameObject.activeInHierarchy && !SidPhoneScreen.QuestAway
                && card.resolvedStyle.visibility == UnityEngine.UIElements.Visibility.Visible, "back in the street they are all on the screen again");
        }

        /// <summary>At home a click on the quest card opens the chores still to do under it: one row each, as wide as the
        /// card; a chore done takes its row away; a second click shuts it.</summary>
        IEnumerator Chores()
        {
            yield return new WaitForSecondsRealtime(0.8f);
            int left = SidChores.TodayCount - SidChores.DoneCount;
            Check(left > 0, "today has chores still to do (" + left + ")");
            Check(SidPhoneScreen.ChoresCanOpen && !SidPhoneScreen.ChoresOpen, "at home the quest card is a button, and its list is shut");
            var card = SidPhoneScreen.Element("Quest"); var list = SidPhoneScreen.Element("Chore list");
            Check(card != null && list != null && list.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None, "nothing hangs under the card yet");
            if (card == null || list == null) yield break;
            SidPhoneScreen.Press("quest");
            yield return Until(() => SidPhoneScreen.ChoresOpen && SidPhoneScreen.Animating == 0, 5);
            yield return new WaitForSecondsRealtime(0.4f);
            Check(SidPhoneScreen.ChoresOpen && list.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.Flex && list.resolvedStyle.opacity > 0.95f, "a click on the card opens the list");
            int rows = SidPhoneScreen.ChoreRows;
            Check(rows == left, "one row for each chore still to do (" + rows + " rows, " + left + " chores)");
            var titles = list.Query<UnityEngine.UIElements.Label>(className: "chore__title").ToList().Select(l => l.text).ToList();
            Check(titles.SequenceEqual(SidChores.Today().Where(c => !SidChores.IsDone(c.id)).Select(c => c.title)), "they are today's chores, in the board's order (" + string.Join(", ", titles) + ")");
            var lb = list.worldBound; var cb = card.worldBound;
            Check(lb.yMin >= cb.yMax - 1 && lb.yMin - cb.yMax < 40 && Mathf.Abs(lb.xMin - cb.xMin) < 2 && Mathf.Abs(lb.width - cb.width) < 2,
                "the list hangs just under the card and is as wide as it (card " + cb.xMin.ToString("F0") + ".." + cb.xMax.ToString("F0") + " down to " + cb.yMax.ToString("F0") + "; list " + lb.xMin.ToString("F0") + ".." + lb.xMax.ToString("F0") + " from " + lb.yMin.ToString("F0") + " to " + lb.yMax.ToString("F0") + ")");
            var rowBoxes = list.Query(className: "chore").ToList().Select(r => r.worldBound).ToList();
            Check(rowBoxes.Count == rows && rowBoxes.All(r => r.xMin >= lb.xMin && r.xMax <= lb.xMax && r.yMin >= lb.yMin && r.yMax <= lb.yMax && r.height > 30), "every row lies inside the list");
            float tall = lb.height;
            yield return PanelShot("07-chores-list-at-home");
            // one chore done: one row fewer, a shorter list
            var done = SidChores.Today().First(c => !SidChores.IsDone(c.id));
            SidChores.MarkDone(done.id);
            yield return Until(() => SidPhoneScreen.ChoreRows == left - 1, 5);
            yield return new WaitForSecondsRealtime(0.4f);
            Check(SidPhoneScreen.ChoreRows == left - 1 && list.worldBound.height < tall - 20, "with " + done.title + " done its row is gone and the list is shorter (" + tall.ToString("F0") + " -> " + list.worldBound.height.ToString("F0") + ")");
            SidPhoneScreen.Press("quest");
            yield return Until(() => !SidPhoneScreen.ChoresOpen && list.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None, 5);
            Check(!SidPhoneScreen.ChoresOpen && list.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None, "a second click shuts it");
        }

        /// <summary>Inside your own house the two side arrows are on the screen (and no Town view button): a click
        /// turns the view of the room an eighth of a turn, the room stays whole in the picture at every heading, the
        /// walls toward the camera open, and the other arrow brings the view back.</summary>
        IEnumerator HomeArrows()
        {
            var hud = SidHUD.I; var view = SidLocationView.Active;
            var left = hud.transform.Find("View controls/Button Turn left"); var right = hud.transform.Find("View controls/Button Turn right");
            Check(view && view.home != null && SidLocationView.CanTurn, "inside your house the view is the house's own, and it can be turned");
            if (!view || !left || !right) yield break;
            Check(left.gameObject.activeInHierarchy && right.gameObject.activeInHierarchy, "inside your house: both turn arrows are on the screen");
            var corners = new Vector3[4]; ((RectTransform)left).GetWorldCorners(corners); float lx = corners[0].x, ly = (corners[0].y + corners[2].y) / 2; ((RectTransform)right).GetWorldCorners(corners);
            Check(lx < Screen.width * 0.1f && corners[2].x > Screen.width * 0.9f && Mathf.Abs(ly - Screen.height / 2f) < Screen.height * 0.06f, "where they always were: one at each side of the screen, half way up");
            Check(!hud.viewButton.gameObject.activeInHierarchy, "and no Town view button in the house");
            var exit = SidLocationHud.I ? SidLocationHud.I.ExitButton : null;
            Check(exit && exit.gameObject.activeInHierarchy, "the house's own buttons (Exit house and the rest) stay");
            float yaw0 = view.ViewYaw; var cam0 = SidCamera.I.transform.position;
            var rb = right.GetComponent<UnityEngine.UI.Button>(); var lb = left.GetComponent<UnityEngine.UI.Button>();
            for (int step = 1; step <= 2; step++)
            {
                rb.onClick.Invoke();
                yield return null;
                yield return Until(() => view.TurnSettled, 5);
                yield return new WaitForSecondsRealtime(0.5f);
                Check(Mathf.Abs(Mathf.DeltaAngle(yaw0 + 45 * step, view.ViewYaw)) < 0.5f && Mathf.Abs(Mathf.DeltaAngle(view.ViewYaw, SidCamera.I.transform.eulerAngles.y)) < 0.5f,
                    "the right arrow turns the view of the room 45 degrees (" + Mathf.DeltaAngle(yaw0, view.ViewYaw).ToString("F0") + " from the door's view)");
                float worst = 0;
                foreach (var c in view.FrameCorners()) { var v = view.Viewport(c); worst = Mathf.Max(worst, Mathf.Max(Mathf.Max(-v.x, v.x - 1), Mathf.Max(-v.y, v.y - 1))); if (v.z <= 0) worst = 9; }
                var me = view.Viewport(Player.transform.position + Vector3.up);
                Check(worst <= 0.001f && me.z > 0 && me.x > 0.02f && me.x < 0.98f && me.y > 0.02f && me.y < 0.98f, "turned " + (45 * step) + " degrees the whole room is still in the picture, and so is the player");
                // nothing drawn stands between the camera and the player (the walls on that side have opened)
                var eye = SidCamera.I.transform.position; var to = Player.transform.position + Vector3.up - eye;
                var blocking = view.home.layout.wallRenderers.Where(r => r && r.enabled && !r.forceRenderingOff && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly
                    && r.bounds.IntersectRay(new Ray(eye, to.normalized), out float d) && d < to.magnitude - 0.3f).Select(r => r.name).ToList();
                Check(blocking.Count == 0, "turned " + (45 * step) + " degrees no wall stands between the camera and the player" + (blocking.Count > 0 ? ": " + string.Join(", ", blocking) : ""));
                yield return Shot("0" + (7 + step) + "-house-turned-" + (45 * step));
            }
            lb.onClick.Invoke(); lb.onClick.Invoke();
            yield return null;
            yield return Until(() => view.TurnSettled, 5);
            yield return new WaitForSecondsRealtime(0.5f);
            Check(Mathf.Abs(Mathf.DeltaAngle(yaw0, view.ViewYaw)) < 0.5f && Vector3.Distance(cam0, SidCamera.I.transform.position) < 0.05f, "the left arrow, twice, brings the view back to where it was");
            // an arrow kept pressed keeps the view turning
            SidLocationView.TurnHeld(10); yield return null; SidLocationView.TurnHeld(10); yield return null;
            Check(Mathf.Abs(Mathf.DeltaAngle(yaw0 + 20, view.ViewYaw)) < 0.5f, "an arrow held turns it steadily (20 degrees in two frames' worth)");
            SidLocationView.TurnHeld(-20); yield return null;
        }

        /// <summary>A picture of the phone HUD's panel (the quest card, the clock, the Phone button and what hangs from
        /// them), drawn at the design's 1920 x 1080 on a plain ground.</summary>
        IEnumerator PanelShot(string name)
        {
            var stage = SidPhoneScreen.Stage;
            var settings = stage != null && stage.panel is UnityEngine.UIElements.IRuntimePanel runtime ? runtime.panelSettings : null;
            if (!settings || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { Info(name + ": no picture (the panel cannot be drawn here)"); yield break; }
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            bool clear = settings.clearColor; var ground = settings.colorClearValue;
            settings.targetTexture = rt; settings.clearColor = true; settings.colorClearValue = new Color(0.78f, 0.72f, 0.60f, 1);
            yield return null; yield return null; yield return new WaitForSecondsRealtime(0.4f);
            var active = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(1920, 1080, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); t.Apply();
            RenderTexture.active = active;
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG()); Destroy(t);
            settings.targetTexture = null; settings.clearColor = clear; settings.colorClearValue = ground;
            yield return null; yield return null;
            rt.Release(); Destroy(rt);
        }

        /// <summary>Walks the player the way <paramref name="dir"/> (world) for a while, with the movement keys.</summary>
        IEnumerator Walk(Vector3 dir, float seconds, System.Func<bool> until = null)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end && (until == null || !until()))
            {
                var cam = SidCamera.I.transform;
                var fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized; var side = Vector3.Cross(Vector3.up, fwd);
                SidPlayer.TestInput = new Vector3(Vector3.Dot(dir, side), 0, Vector3.Dot(dir, fwd));
                yield return null;
            }
            SidPlayer.TestInput = Vector3.zero;
            yield return null;
        }

        /// <summary>The floating deck beside the wharf: it bears the player from end to end, it is reached from the
        /// pier by its gangway, a swimmer cannot pass under it, and climbs out onto it.</summary>
        IEnumerator Deck(float sea)
        {
            var deck = SidWharfDeck.Deck;
            Check(deck, "the floating deck beside the wharf has a body" + (deck ? " (" + deck.bounds.size.ToString("F1") + " at " + deck.bounds.center.ToString("F1") + (SidWharfDeck.FromModel ? ", read from the model)" : ", the measured size)") : ""));
            if (!deck) yield break;
            Check(SidWharfDeck.Gangway, "and so has its gangway" + (SidWharfDeck.Gangway ? " (" + SidWharfDeck.Gangway.bounds.size.ToString("F1") + " at " + SidWharfDeck.Gangway.bounds.center.ToString("F1") + ")" : ""));
            var b = deck.bounds; float top = b.max.y;
            Check(top > sea + 0.3f && top < sea + 0.8f && b.min.y < sea - 1f, "it stands half a metre out of the water and reaches well under it (top " + top.ToString("F2") + ", sea " + sea.ToString("F2") + ")");
            // standing on it, at the west end
            var stand = new Vector3(b.min.x + 1.5f, top + 0.05f, b.center.z);
            Player.Teleport(stand, 90); Physics.SyncTransforms();
            yield return new WaitForSecondsRealtime(1.2f);
            var p = Player.transform.position;
            Check(!Player.Swimming && Mathf.Abs(p.y - top) < 0.12f, "set down on the deck, the player stands on it (feet at " + p.y.ToString("F2") + ", planks at " + top.ToString("F2") + ")");
            // walking its whole length
            float lowest = p.y; bool swam = false;
            float endX = b.max.x - 1.2f; float began = Time.realtimeSinceStartup;
            while (Player.transform.position.x < endX && Time.realtimeSinceStartup - began < 25)
            {
                yield return Walk(Vector3.right, 0.25f);
                lowest = Mathf.Min(lowest, Player.transform.position.y); swam |= Player.Swimming;
            }
            p = Player.transform.position;
            Check(p.x >= endX - 0.3f && !swam && lowest > top - 0.12f, "walked from one end of the deck to the other without sinking into it (" + (p.x - stand.x).ToString("F1") + " m; lowest the feet went: " + lowest.ToString("F2") + ")");
            // up the gangway to the pier
            if (SidWharfDeck.Gangway)
            {
                var g = SidWharfDeck.Gangway.bounds;
                Player.Teleport(new Vector3(g.center.x, top + 0.05f, b.max.z - 1f), 0); Physics.SyncTransforms();
                yield return new WaitForSecondsRealtime(0.8f);
                swam = false; began = Time.realtimeSinceStartup;
                while (Player.transform.position.z < g.max.z + 1f && Time.realtimeSinceStartup - began < 25)
                {
                    yield return Walk(Vector3.forward, 0.25f);
                    swam |= Player.Swimming;
                }
                p = Player.transform.position;
                Check(!swam && p.z >= g.max.z + 0.7f && p.y > top + 0.8f, "from the deck the gangway leads up onto the pier (now at " + p.ToString("F1") + ")");
                // and back down it onto the deck
                began = Time.realtimeSinceStartup;
                while (Player.transform.position.z > b.max.z - 1f && Time.realtimeSinceStartup - began < 25)
                {
                    yield return Walk(Vector3.back, 0.25f);
                    swam |= Player.Swimming;
                }
                yield return new WaitForSecondsRealtime(0.5f);
                p = Player.transform.position;
                Check(!swam && !Player.Swimming && p.z <= b.max.z - 0.7f && Mathf.Abs(p.y - top) < 0.12f, "and back down onto the deck, dry (now at " + p.ToString("F1") + ")");
            }
            // a swimmer cannot pass under it: from the water north of it, swimming south
            var water = new Vector3(b.center.x + 6, sea - SidPlayer.SwimDepth, b.max.z + 2.2f);
            Player.Teleport(water, 180); Physics.SyncTransforms();
            typeof(SidPlayer).GetMethod("SetSwimming", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(Player, new object[] { true });
            yield return null; yield return null;
            Check(Player.Swimming, "in the water beside the deck");
            if (!Player.Swimming) yield break;
            yield return Walk(Vector3.back, 5f);
            p = Player.transform.position;
            Check(Player.Swimming && p.z > b.max.z, "swimming at the deck, the swimmer is stopped by its side (z " + p.z.ToString("F2") + ", the deck's edge at " + b.max.z.ToString("F2") + ")");
            yield return Shot("04-floating-deck-swimmer-beside-it");
            // and "Go to Shore" from there climbs out onto it (it is the nearest shore)
            SidHUD.I.ShoreButton.onClick.Invoke();
            float real0 = Time.realtimeSinceStartup;
            while (Player.Swimming && Player.Shore.Active && Time.realtimeSinceStartup - real0 < 60) yield return null;
            yield return new WaitForSecondsRealtime(0.6f);
            p = Player.transform.position;
            bool onDeck = p.x > b.min.x && p.x < b.max.x && p.z > b.min.z && p.z < b.max.z && Mathf.Abs(p.y - top) < 0.15f;
            Check(!Player.Swimming, "\"Go to Shore\" from beside the deck climbs out (at " + p.ToString("F1") + (onDeck ? ", onto the deck)" : ")"));
            Check(onDeck, "onto the deck itself, which is the nearest place to stand");
            yield return Shot("05-floating-deck-standing-on-it");
        }

        /// <summary>About how high a short sound is, in Hz, from how often its wave crosses zero in its loudest
        /// fifth of a second; -1 when its samples cannot be read.</summary>
        static float Pitch(AudioClip clip)
        {
            if (!clip) return -1;
            var data = new float[clip.samples * clip.channels];
            try { if (!clip.GetData(data, 0)) return -1; } catch { return -1; }
            int n = clip.samples, ch = clip.channels, window = Mathf.Min(n, clip.frequency / 5);
            var mono = new float[n];
            for (int i = 0; i < n; i++) { float v = 0; for (int c = 0; c < ch; c++) v += data[i * ch + c]; mono[i] = v / ch; }
            int best = 0; float bestEnergy = -1, energy = 0;
            for (int i = 0; i < n; i++)
            {
                energy += mono[i] * mono[i];
                if (i >= window) energy -= mono[i - window] * mono[i - window];
                if (i >= window - 1 && energy > bestEnergy) { bestEnergy = energy; best = i - window + 1; }
            }
            if (bestEnergy <= 0) return -1;
            int crossings = 0;
            for (int i = best + 1; i < best + window; i++) if ((mono[i - 1] < 0) != (mono[i] < 0)) crossings++;
            return crossings * 0.5f * clip.frequency / window;
        }

        static bool AudioAvailable => AudioSettings.outputSampleRate > 0 && SidAudio.I && SidAudio.I.MusicPlaying;

        /// <summary>Only the room shown is drawn and lit, and nothing of another room can be used.</summary>
        void ShowsOnly(SidRoomView view, int room)
        {
            int bit = 1 << room, wrong = 0, shown = 0;
            for (int i = 0; i < view.renderers.Count; i++)
            {
                if (!view.renderers[i]) continue;
                bool on = (view.masks[i] & bit) != 0;
                if (view.renderers[i].forceRenderingOff == on) wrong++;
                if (on) shown++;
            }
            int lightsWrong = 0;
            for (int i = 0; i < view.lights.Count; i++) if (view.lights[i] && view.lights[i].enabled != ((view.lightMasks[i] & bit) != 0)) lightsWrong++;
            Check(wrong == 0 && lightsWrong == 0 && shown > 4, "only the " + view.CurrentName.ToLowerInvariant() + " is drawn and lit (" + shown + " of " + view.renderers.Count + " pieces)");
            // every piece drawn lies in this room (or in the wall it shares): nothing of another room is in the picture
            var rect = view.CurrentRect; float worst = 0; string worstName = "";
            for (int i = 0; i < view.renderers.Count; i++)
            {
                var r = view.renderers[i];
                if (!r || r.forceRenderingOff || r.name.StartsWith("Backdrop") || r.name.StartsWith("Plinth")) continue;
                var b = r.bounds; var c = view.transform.InverseTransformPoint(b.center);
                // (the bounds are world-aligned: the frame may be turned a quarter or a half turn, so use their largest extent both ways)
                var e = view.transform.InverseTransformVector(b.extents); e = new Vector3(Mathf.Abs(e.x), 0, Mathf.Abs(e.z));
                float over = Mathf.Max(Mathf.Max(rect.xMin - (c.x - e.x), (c.x + e.x) - rect.xMax), Mathf.Max(rect.yMin - (c.z - e.z), (c.z + e.z) - rect.yMax));
                if (over > worst) { worst = over; worstName = r.name; }
            }
            Check(worst < 0.45f, "nothing drawn reaches into another room (furthest: " + worstName + ", " + worst.ToString("F2") + " m past the room's walls)");
            var furniture = view.GetComponentsInChildren<SidFurniture>(true).Where(x => x.gameObject.activeInHierarchy).ToList();
            int strays = furniture.Count(x => view.RoomAt(view.transform.InverseTransformPoint(x.transform.position)) != room && x.GetComponentsInChildren<Renderer>().Any(r => !r.forceRenderingOff));
            Check(strays == 0, "no furniture of another room is drawn (" + furniture.Count + " pieces in the house)");
        }
    }
}
