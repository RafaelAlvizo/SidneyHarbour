using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance checks for SH-053 (-sidneySh053Audit folder, with an isolated -sidneySaveDir and
    /// -sidneyClickMove for the players' own camera): the one jazz soundtrack that plays on through doors, the cosy
    /// sound in the bell's place, a kit cottage shown one room per view, the swimming sounds, no swimming instructions
    /// on the HUD, and "Go to Shore" (there only while you swim; it finds the nearest ledge, swims there and climbs
    /// out; a key gives the controls back).  Writes checks.txt and pictures of each room to the folder, then quits
    /// (exit code 0 = pass).</summary>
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
            Check(Enumerable.Range(0, 3).All(i => SidAudio.Clip("swim_stroke_" + i)) && SidAudio.Clip("swim_enter"), "the swimming sounds are in (three strokes, slipping in)");
            var theme = SidAudio.Clip(SidAudio.Theme);
            Check(theme && theme.length > 60, "the jazz theme is in (" + (theme ? theme.length.ToString("F0") + " s" : "missing") + ")");
            var sources = SidAudio.I.GetComponents<AudioSource>();
            Check(sources.Count(s => s.clip && s.clip.name.StartsWith("music_")) == 1, "one music source, one tune (" + string.Join(", ", sources.Where(s => s.clip && s.clip.name.StartsWith("music_")).Select(s => s.clip.name)) + ")");
            Check(SidAudio.I.MusicPlaying, "the soundtrack already plays before a game starts");

            Game.NewGame("SH-053 test", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => Playing, 150);      // (a slow machine takes its time over the first frames of the town)
            Check(Playing, "a fresh adventure starts");
            if (!Playing) yield break;
            SidWorld.I.clockRunning = false; SidSave.State.minutes = 660;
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
            }
            else Check(false, "the cottage is built");

            // ---- swimming: no instructions, the button, the way to the shore
            float sea = SidWorld.I.seaY; var area = SidWorld.I.NavigationArea;
            var hud = SidHUD.I; var button = hud ? hud.ShoreButton : null;
            yield return null; yield return null;
            Check(button && !button.gameObject.activeSelf, "on land there is no \"Go to Shore\" button");
            var starts = new List<Vector3> { new Vector3(100, sea - SidPlayer.SwimDepth, 0) };
            // (and from far out, towards the edge of the harbour)
            var far = new Vector3(Mathf.Lerp(100, area.Bounds.xMax - 6, 0.7f), sea - SidPlayer.SwimDepth, 0);
            if (area.WaterAt(far)) starts.Add(far);
            int trip = 0;
            foreach (var start in starts)
            {
                trip++;
                Player.Teleport(start, 90); Physics.SyncTransforms();
                typeof(SidPlayer).GetMethod("SetSwimming", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(Player, new object[] { true });
                yield return null; yield return null;
                Check(Player.Swimming, "trip " + trip + ": swimming at " + start.ToString("F0"));
                if (!Player.Swimming) continue;
                yield return new WaitForSecondsRealtime(0.3f);
                Check(button.gameObject.activeInHierarchy, "trip " + trip + ": \"Go to Shore\" shows while swimming");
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
                button.onClick.Invoke();
                Check(Player.Shore.Active, "trip " + trip + ": \"Go to Shore\" is on its way");
                float t0 = Time.time, real0 = Time.realtimeSinceStartup; float swum = 0; var last = from; bool strokes = false;
                while (Player.Swimming && Player.Shore.Active && Time.realtimeSinceStartup - real0 < 240)
                {
                    yield return null;
                    swum += Vector3.ProjectOnPlane(Player.transform.position - last, Vector3.up).magnitude; last = Player.transform.position;
                    strokes |= SidAudio.I.SwimPlaying;
                }
                var p = Player.transform.position;
                Info("trip " + trip + ": swam " + swum.ToString("F1") + " m in " + (Time.time - t0).ToString("F1") + " s of game time, out at " + p.ToString("F1") + " (landing " + Player.Shore.Landing.ToString("F1") + ")");
                Check(!Player.Swimming && !Player.Shore.Active, "trip " + trip + ": it reaches a shore and climbs out");
                Check(p.y > sea && area.Contains(p) && !area.WaterAt(p) || Player.Navigation.Floor(p, p.y, out _), "trip " + trip + ": standing on dry land inside the town");
                Check(Vector3.ProjectOnPlane(p - Player.Shore.Landing, Vector3.up).magnitude < 1.5f, "trip " + trip + ": where the route said it would land");
                Check(!Player.Navigation.BoatBelow(p) && Player.Navigation.DryLandAbove(p, sea), "trip " + trip + ": on the shore itself, not on a boat");
                yield return null; yield return null;
                Check(!button.gameObject.activeSelf, "trip " + trip + ": the button is gone as soon as you are out");
                yield return new WaitForSecondsRealtime(0.4f);
                Check(!SidAudio.I.SwimPlaying, "trip " + trip + ": no swimming sound rings on after getting out");
                if (trip == 1) Check(strokes || !AudioAvailable, "the stroke sound plays while swimming");
            }
            Check(errors == 0, "no Unity errors or exceptions");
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
