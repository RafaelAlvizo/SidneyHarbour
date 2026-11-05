using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Update 2.0 acceptance tour (-sidneyUpdate2Test): plots, house building, doors, decorating,
    /// save/reload, weather phases, NPC metrics, wardrobe, the environment sweep and regressions (shops, talk,
    /// Esc).  Plays through the real interactions where it can (prompts, doors, windows) and writes
    /// Reports/Sidney/Update2Audit/checks.txt + screenshots.  Uses its own test save; never the player's.</summary>
    public sealed class SidUpdate2Audit : MonoBehaviour
    {
        const string Flag = "-sidneyUpdate2Test";
        string folder; int failures, errors, shot;
        readonly List<string> lines = new List<string>();

        // a clean test save every run (BeforeSceneLoad: SidGame.Awake reads settings from this folder)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Wipe()
        {
            if (!Environment.GetCommandLineArgs().Contains(Flag)) return;
            try { var d = SidSave.Dir; foreach (var f in Directory.GetFiles(d)) File.Delete(f); } catch (Exception e) { Debug.LogWarning("update2 audit: " + e.Message); }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (Environment.GetCommandLineArgs().Contains(Flag)) new GameObject("Update 2.0 audit").AddComponent<SidUpdate2Audit>(); }

        void Awake()
        {
            folder = Path.Combine(SidSave.ReportsDir, "Update2Audit"); Directory.CreateDirectory(folder);
            foreach (var f in Directory.GetFiles(folder, "*.png")) File.Delete(f);
            Application.logMessageReceived += (m, s, t) =>
            {
                if (t != LogType.Error && t != LogType.Exception) return;
                errors++; Note("ERROR " + m.Split('\n')[0] + (t == LogType.Exception ? " @ " + s.Split('\n')[0] : ""));
            };
            StartCoroutine(Main());
            StartCoroutine(Watchdog());
        }

        // ------------------------------------------------------------------ helpers
        void Note(string s) { lines.Add(s); Flush(); }
        void Flush() { try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        bool Check(bool ok, string label) { Note((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; return ok; }
        void Info(string s) => Note("INFO " + s);
        IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
        IEnumerator Until(Func<bool> f, float timeout)
        {
            float end = Time.realtimeSinceStartup + timeout;
            while (Time.realtimeSinceStartup < end) { bool ok; try { ok = f(); } catch { ok = false; } if (ok) yield break; yield return null; }
        }
        SidGame Game => SidGame.I;
        SidPlayer Player => SidPlayer.I;
        bool InPlay => Game && Game.Mode == SidGame.GameMode.Play;
        void CameraAt(Vector3 pos, Vector3 look, float fov = 48)
        {
            var c = SidCamera.I; c.Shot(pos, look, fov); c.transform.position = pos; c.transform.LookAt(look); c.cam.fieldOfView = fov;
        }
        /// <summary>Render the game camera + UI into a texture (works for a minimised window) and save it.</summary>
        IEnumerator Capture(string name, float delay = .6f)
        {
            yield return new WaitForSecondsRealtime(delay);
            var cam = SidCamera.I ? SidCamera.I.cam : Camera.main; var canvas = SidUI.Root;
            var mode = canvas.renderMode; var canvasCamera = canvas.worldCamera; var distance = canvas.planeDistance;
            var previous = cam.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 1;
            cam.targetTexture = rt; Canvas.ForceUpdateCanvases(); cam.Render(); RenderTexture.active = rt;
            var t = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0); t.Apply();
            cam.targetTexture = previous; RenderTexture.active = active; canvas.renderMode = mode; canvas.worldCamera = canvasCamera; canvas.planeDistance = distance; RenderTexture.ReleaseTemporary(rt);
            File.WriteAllBytes(Path.Combine(folder, (++shot).ToString("00") + "-" + name + ".png"), t.EncodeToPNG()); Destroy(t);
            Info("shot " + shot.ToString("00") + "-" + name + "  [" + RenderState(cam) + "]");
        }
        /// <summary>What shapes the look of a frame (for diagnosing a washed-out or dark shot).</summary>
        static string RenderState(Camera cam)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("cam ").Append(cam.transform.position.ToString("F1")).Append(" pitch ").Append(cam.transform.eulerAngles.x.ToString("F0"))
              .Append(" fog ").Append(RenderSettings.fog ? RenderSettings.fogMode + " " + RenderSettings.fogDensity.ToString("F4") + " #" + ColorUtility.ToHtmlStringRGB(RenderSettings.fogColor) : "off")
              .Append(" amb ").Append(RenderSettings.ambientMode).Append(" sky #").Append(ColorUtility.ToHtmlStringRGB(RenderSettings.ambientSkyColor))
              .Append(" eq #").Append(ColorUtility.ToHtmlStringRGB(RenderSettings.ambientEquatorColor))
              .Append(" sun ").Append(RenderSettings.sun ? RenderSettings.sun.intensity.ToString("F2") : "-");
            foreach (var v in FindObjectsByType<UnityEngine.Rendering.PostProcessing.PostProcessVolume>(FindObjectsSortMode.None))
                if (v.isActiveAndEnabled) sb.Append(" vol ").Append(v.name).Append(" w").Append(v.weight.ToString("F2")).Append(v.isGlobal ? " global" : "");
            var layer = cam.GetComponent<UnityEngine.Rendering.PostProcessing.PostProcessLayer>();
            if (layer) sb.Append(" ppfog ").Append(layer.fog.enabled);
            return sb.ToString();
        }
        /// <summary>Run a section; an exception fails the section instead of stopping the tour.</summary>
        IEnumerator Section(string name, IEnumerator body)
        {
            Note("== " + name);
            while (true)
            {
                object cur;
                try { if (!body.MoveNext()) break; cur = body.Current; }
                catch (Exception e) { Check(false, name + " threw " + e.GetType().Name + ": " + e.Message); Debug.LogWarning(e); break; }
                yield return cur;
            }
            if (Game && Game.Mode != SidGame.GameMode.Play && Game.Started)
            {
                // leave every section in plain play
                for (int i = 0; i < 6 && SidWindows.HasOpen; i++) SidWindows.CloseTop();
                if (SidDecor.Active) SidDecor.TestEnd();
                if (Game.Mode == SidGame.GameMode.Paused) SidMenu.HidePause();
                yield return Until(() => InPlay, 3);
            }
        }
        IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(14 * 60);
            Check(false, "tour finished within 14 minutes (watchdog)");
            Finish(2);
        }
        void Finish(int code)
        {
            Note("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(code != 0 ? code : failures == 0 && errors == 0 ? 0 : 1);
        }

        // ------------------------------------------------------------------ tour
        IEnumerator Main()
        {
            Info("Update 2.0 audit " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + " " + Screen.width + "x" + Screen.height);
            yield return Wait(4);
            yield return Section("title and default character", Title());
            Game.NewGame("Update Two", new SidLook { modelId = SidLooks.DefaultModel });
            yield return Until(() => InPlay && Game.Started, 30);
            Check(InPlay, "new game reaches play");
            var world = SidWorld.I; world.clockRunning = false; SidSave.State.minutes = 11 * 60; SidSave.State.coins = 5000;
            if (SidWeather.I) SidWeather.I.TestSetWeather(1, true);
            yield return Wait(1);
            yield return Section("housing", Housing());
            yield return Section("decorating", Decorating());
            yield return Section("furniture rendering", FurnitureRendering());
            yield return Section("save and reload", Reload());
            if (world.HasCottage) yield return Section("cottage decorating", Cottage());       // (retired: its lot is plot P8)
            yield return Section("weather", Weather());
            yield return Section("npc animation", Npcs());
            yield return Section("wardrobe", Wardrobe());
            yield return Section("environment sweep", Environment_());
            yield return Section("regressions", Regressions());
            Check(errors == 0, "no runtime errors or exceptions");
            Finish(0);
        }

        IEnumerator Title()
        {
            yield return Until(() => SidMenuStage.I && SidMenuStage.I.Shown, 10);
            var shown = SidMenuStage.I ? SidMenuStage.I.Shown : null;
            Check(shown && shown.castId == "hero_explorer", "title screen shows Alex (" + (shown ? shown.castId : "none") + ")");
            var heroes = Player.heroes ?? new SidCharacter[0];
            Check(heroes.Length == 1 && heroes[0] && heroes[0].castId == "hero_explorer", "Player root carries only Alex (" + string.Join(",", heroes.Where(h => h).Select(h => h.castId)) + ")");
            var children = Player.GetComponentsInChildren<SidCharacter>(true).Select(c => c.castId).ToArray();
            Check(!children.Contains("hero_boy") && !children.Contains("hero_girl"), "Leo and Mia are not in the Player root (" + string.Join(",", children) + ")");
            Check(SidLooks.DefaultModel == "hero_explorer", "default model is hero_explorer");
            yield return Capture("title");
            SidMenu.ShowCreator(); yield return Wait(.6f);
            yield return Capture("character-creator");
            SidMenu.ShowMain(); yield return Wait(.3f);
        }

        IEnumerator Housing()
        {
            var hs = SidHousing.I;
            if (!Check(hs && hs.Ready, "housing installed (plots + house types)")) yield break;
            var ids = hs.PlotIds.ToList();
            Info("plots " + string.Join(", ", ids) + "\n" + hs.TestState());
            Check(ids.Count >= 3, "at least three plots available (" + ids.Count + ")");
            Check(!hs.Neighborhood || ids.All(hs.IsFree) && hs.StandingHouseCount == 0, "fresh neighborhood has every valid lot empty and selectable");
            var plot = hs.Plot(ids[0]);
            // walk up to the lot: the highlight shows and the E prompt offers it
            Player.Teleport(plot.World(0, plot.size.y / 2 + 1.6f, plot.groundY + 0.05f), plot.yaw + 180); yield return Wait(1.2f);
            var views = FindObjectsByType<SidHousePlotView>(FindObjectsSortMode.None);
            Check(views.Any(v => v.isActiveAndEnabled), "plot highlights exist and are active near a free plot (" + views.Length + ")");
            var t = Player.Target;
            Check(t && t.kind == SidKind.Plot && t.key == "E", "E prompt offers the plot (" + (t ? t.Prompt : "no target") + ")");
            hs.FramePlot(plot); yield return Capture("plot-highlight", 1.6f);
            // real flow: interact -> preview + claim window -> cancel keeps the plot free
            if (t && t.kind == SidKind.Plot)
            {
                Game.Interact(t); yield return Until(() => SidHousingClaim.IsOpen, 3);
                Check(SidHousingClaim.IsOpen, "pressing E on the plot opens the claim window with a preview");
                yield return Capture("claim-preview", 1.4f);
                if (SidHousingClaim.Current) SidHousingClaim.Current.Abort();
                yield return Until(() => !SidHousingClaim.IsOpen && InPlay, 3);
                Check(!SidHousingClaim.IsOpen && hs.IsFree(plot.id) && hs.Owned == null, "cancel closes the window and leaves the plot free");
            }
            // claim (test hook: same build path as Confirm, without coins/cutscene)
            Check(hs.TestClaim(plot.id, ""), "claim " + plot.id);
            yield return Until(() => hs.Mine != null && !hs.Building, 6);
            var ctx = hs.HouseContext;
            Check(ctx != null && SidHomes.Get(plot.id) != null && SidSave.State.activeHome == plot.id, "house registered as the active home");
            Check(ctx != null && ctx.items.Count >= 20, "starter furniture seeded (" + (ctx != null ? ctx.items.Count : 0) + ")");
            Check(!hs.IsFree(plot.id), "claimed plot is no longer selectable");
            Check(!hs.Neighborhood || hs.ResidentCount == ids.Count - 1 && hs.StandingHouseCount == ids.Count, "confirmation populates every remaining lot exactly once");
            var view = views.FirstOrDefault(v => v && v.name.Contains(plot.id));
            var house = hs.Mine;
            if (house != null && house.root)
            {
                var b = new Bounds(house.root.transform.position, Vector3.zero); foreach (var r in house.root.GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
                float ground = plot.groundY;
                Check(Mathf.Abs(house.root.transform.position.y - ground) < 0.25f, "house base sits on the ground (" + house.root.transform.position.y.ToString("F2") + " vs " + ground.ToString("F2") + ")");
                Check(house.root.GetComponentInChildren<UnityEngine.AI.NavMeshObstacle>() && house.root.GetComponentsInChildren<Collider>().Length >= 3, "house has colliders and a navmesh obstacle");
                var fwd = Quaternion.Euler(0, plot.yaw, 0) * Vector3.forward;
                Check(Vector3.Dot(house.root.transform.forward, fwd) > 0.95f, "house faces the street");
                CameraAt(plot.World(6, plot.size.y / 2 + 9, plot.groundY + 4.5f), plot.World(0, 0, plot.groundY + 2), 50); yield return Capture("house-built", 1.2f);
            }
            // walk to the door: "Enter house" prompt, then in and out three times
            var outside = hs.HouseOutside;
            // walk up the path to the foot of the porch steps, facing the door, as a player would
            var doorT = hs.HouseDoor;
            if (doorT && outside)
            {
                var toDoor = doorT.position - outside.position; toDoor.y = 0;
                Player.Teleport(outside.position + toDoor.normalized * 1.1f, Quaternion.LookRotation(toDoor).eulerAngles.y); yield return Wait(.8f);
            }
            var dt = Player.Target;
            Check(dt && dt.kind == SidKind.Door && dt.Prompt == "Enter house", "door prompt reads 'Enter house' (" + (dt ? dt.Prompt : "none") + ")");
            for (int k = 0; k < 3; k++)
            {
                Check(hs.TestEnter(), "enter house #" + (k + 1)); yield return Until(() => hs.InsideHouse && InPlay, 4); yield return Wait(.3f);
                Check(hs.InsideHouse && SidRoom.Current != null && Player.InInterior, "inside the house #" + (k + 1));
                var blockers = Physics.OverlapCapsule(Player.transform.position + Vector3.up * .35f, Player.transform.position + Vector3.up * 1.4f,
                    .25f, ~(1 << 2 | 1 << 4 | 1 << 8), QueryTriggerInteraction.Ignore)
                    .Where(c => c && c.transform != Player.transform && !c.transform.IsChildOf(Player.transform)).ToArray();
                Check(blockers.Length == 0, "arrival spot clear");
                foreach (var blocker in blockers) Info("arrival blocker: " + blocker.transform.root.name + "/" + blocker.name + " bounds " + blocker.bounds);
                if (k == 0)
                {
                    var et = Player.Target;
                    Info("inside, nearest prompt: " + (et ? et.Prompt : "none"));
                    yield return Capture("house-interior", .8f);
                }
                Check(hs.TestExit(), "exit house #" + (k + 1)); yield return Until(() => !hs.InsideHouse && SidRoom.Current == null && InPlay, 4); yield return Wait(.3f);
                Check(!hs.InsideHouse && SidRoom.Current == null && outside && Vector3.Distance(Player.transform.position, outside.position) < 0.8f, "back outside in front of the house #" + (k + 1));
            }
            Game.ResetToHome(); yield return Wait(.4f);
            Check(outside && Vector3.Distance(Player.transform.position, outside.position) < 0.8f, "home spawn is the claimed house's front path");
            // moving: the house and its furniture go to another plot, the first plot is free again
            var other = ids.Skip(1).FirstOrDefault(id => hs.IsFree(id));
            if (hs.Neighborhood) Check(!hs.TestClaim(ids[ids.Count - 1], ""), "confirmed home is permanent for this adventure");
            if (other != null)
            {
                int n = ctx.items.Count;
                Check(hs.TestClaim(other, ""), "move to " + other); yield return Until(() => hs.Mine != null && !hs.Building, 6);
                Check(SidHomes.Get(plot.id) == null && hs.IsFree(plot.id) && hs.HouseContext != null && hs.HouseContext.id == other && hs.HouseContext.items.Count == n, "moved with the furniture; first plot free again");
                Check(hs.TestClaim(plot.id, ""), "move back to " + plot.id); yield return Until(() => hs.Mine != null && !hs.Building, 6);
            }
            Info(hs.TestState());
        }

        IEnumerator Decorating()
        {
            var hs = SidHousing.I; if (!hs || hs.Mine == null) { Check(false, "decorating needs a house"); yield break; }
            Check(hs.TestEnter(), "enter the house to decorate"); yield return Until(() => hs.InsideHouse && InPlay, 4); yield return Wait(2.0f);   // the indoor camera eases into its pitch range
            var cam = SidCamera.I; float yaw0 = cam.yaw, pitch0 = cam.pitch; bool fp0 = cam.firstPerson;
            Check(SidDecor.TestBegin(), "decoration mode starts inside your house");
            yield return Wait(1.2f);
            Check(SidDecor.Active && SidDecor.Ctx != null && SidDecor.Ctx.id == hs.HouseContext.id && cam.mode == SidCamera.CamMode.Decorate, "decorate camera + context (" + SidDecor.Describe() + ")");
            yield return Capture("decorate-house", .8f);
            var ctx = SidDecor.Ctx; var L = ctx.layout;
            // find a free floor spot for a plant on a 0.5 m grid
            Vector3 spot = Vector3.zero; bool found = false;
            foreach (var room in L.rooms)
            {
                for (float x = room.xMin + .6f; x < room.xMax - .6f && !found; x += .5f)
                    for (float z = room.yMin + .6f; z < room.yMax - .6f && !found; z += .5f)
                        if (SidDecor.IsValidAt("furn_plant_small", new Vector3(x, 0, z), 0) == null) { spot = new Vector3(x, 0, z); found = true; }
                if (found) break;
            }
            Check(found, "a free floor spot exists for a new plant");
            string uid = found ? SidDecor.TestPlace("furn_plant_small", spot, 0) : null;
            Check(!string.IsNullOrEmpty(uid), "place a plant (" + (uid ?? SidDecor.LastTestError) + ")");
            string clash = SidDecor.IsValidAt("furn_armchair", spot, 0);
            Check(clash != null, "placing a chair on top of the plant is refused (" + clash + ")");
            // walls and doorways
            var wall = L.walls.OrderByDescending(w => w.Length).First();
            var mid = (wall.a + wall.b) / 2 + wall.inward * .3f;
            string inWall = SidDecor.IsValidAt("furn_bookshelf", new Vector3(mid.x - wall.inward.x * .6f, 0, mid.y - wall.inward.y * .6f), 0);
            Check(inWall != null, "a bookshelf pushed into a wall is refused (" + inWall + ")");
            if (L.keepClear.Count > 0)
            {
                var k = L.keepClear[0];
                string door = SidDecor.IsValidAt("furn_armchair", new Vector3(k.center.x, 0, k.center.y), 0);
                Check(door != null, "furniture in the doorway / walkway is refused (" + door + ")");
            }
            // move + rotate, then put away
            if (!string.IsNullOrEmpty(uid))
            {
                Vector3 spot2 = spot; bool f2 = false;
                for (float dx = -1.5f; dx <= 1.5f && !f2; dx += .5f)
                    for (float dz = -1.5f; dz <= 1.5f && !f2; dz += .5f)
                        if ((dx != 0 || dz != 0) && SidDecor.IsValidAt("furn_plant_small", spot + new Vector3(dx, 0, dz), 90, null, uid) == null) { spot2 = spot + new Vector3(dx, 0, dz); f2 = true; }
                Check(f2 && SidDecor.TestMove(uid, spot2, 90), "move and rotate the plant");
                var piece = ctx.items.Find(p => p.uid == uid);
                Check(piece != null && piece.local && Mathf.Abs(Mathf.DeltaAngle(piece.lyaw, 90)) < .5f && Vector3.Distance(piece.LocalPos, spot2) < .02f, "saved pose is the snapped target (local " + (piece != null ? piece.LocalPos.ToString("F2") + " yaw " + piece.lyaw.ToString("F0") : "-") + ")");
                int bag = SidSave.State.Count("furn_plant_small");
                Check(SidDecor.TestStore(uid) && SidSave.State.Count("furn_plant_small") == bag + 1 && ctx.items.Find(p => p.uid == uid) == null, "put away returns the plant to the bag");
            }
            // wall art on a wall: the first free spot along the walls, at a comfortable height
            string art = null, artWhy = null;
            foreach (var wseg in L.walls.OrderByDescending(w => w.Length))
            {
                for (float u = .25f; u <= .75f && art == null; u += .125f)
                    for (float h = 0f; h <= 0.3f && art == null; h += .15f)        // the frame hangs 1.3-1.9 m up its own model
                    {
                        var p2 = Vector2.Lerp(wseg.a, wseg.b, u) + wseg.inward * .3f;
                        var at = new Vector3(p2.x, h, p2.y);
                        artWhy = SidDecor.IsValidAt("furn_wall_art", at, 0, "wall");
                        if (artWhy == null) art = SidDecor.TestPlace("furn_wall_art", at, 0, "wall");
                    }
                if (art != null) break;
            }
            Check(!string.IsNullOrEmpty(art), "hang wall art on a wall (" + (art ?? artWhy ?? SidDecor.LastTestError) + ")");
            // a lamp on a table: the first table top with a clear corner
            string lamp = null, lampWhy = null, lampOn = "";
            foreach (var table in ctx.items.Where(p => p.item == "furn_side_table" || p.item == "furn_nightstand" || p.item == "furn_coffee_table" || p.item == "furn_dining_table").ToList())
            {
                foreach (var off in new[] { new Vector3(.42f, 0, .18f), new Vector3(-.42f, 0, .18f), new Vector3(.42f, 0, -.18f), new Vector3(-.42f, 0, -.18f), new Vector3(.12f, 0, .1f) })
                {
                    var at = table.LocalPos + Quaternion.Euler(0, table.lyaw, 0) * off + Vector3.up * 1.2f;
                    lampWhy = SidDecor.IsValidAt("furn_table_lamp", at, table.lyaw, "surface");
                    if (lampWhy == null) { lamp = SidDecor.TestPlace("furn_table_lamp", at, table.lyaw, "surface"); lampOn = table.item; break; }
                }
                if (lamp != null) break;
            }
            Check(!string.IsNullOrEmpty(lamp), "a table lamp stands on a table top (" + (lamp != null ? lampOn : lampWhy ?? SidDecor.LastTestError) + ")");
            // essentials can never be lost
            var bed = ctx.items.FirstOrDefault(p => p.item.StartsWith("furn_bed"));
            if (bed != null && ctx.items.Count(p => p.item.StartsWith("furn_bed")) == 1)
                Check(!SidDecor.TestStore(bed.uid), "the home's only bed cannot be put away");
            if (SidDecor.I) { SidDecor.I.TestView(2); yield return Capture("decorate-house-view2", 1.2f); }
            SidDecor.TestEnd(); yield return Until(() => InPlay, 3); yield return Wait(.6f);
            Check(InPlay && !SidDecor.Active && cam.mode == SidCamera.CamMode.Follow && Cursor.lockState == CursorLockMode.Locked, "leaving decoration restores play camera and input");
            Check(Mathf.Abs(Mathf.DeltaAngle(cam.yaw, yaw0)) < 1f && Mathf.Abs(cam.pitch - pitch0) < 1f && cam.firstPerson == fp0, "camera yaw/pitch/view restored exactly (yaw " + yaw0.ToString("F1") + " -> " + cam.yaw.ToString("F1") + ", pitch " + pitch0.ToString("F1") + " -> " + cam.pitch.ToString("F1") + ")");
            var visible = Player.body && Player.body.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly);
            Check(visible || cam.firstPerson, "player body visible again");
            yield return Capture("house-decorated", .6f);
            // paint shows on the plot house's own walls (review F2)
            var shell = ctx.frame ? ctx.frame.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.transform.parent == ctx.frame && r.sharedMaterials.Any(m => m && m.name.StartsWith("M_InteriorHouse"))) : null;
            var tint = new Color(0.78f, 0.86f, 0.95f);
            SidHome.SetPaint(ctx, tint, true);
            bool painted = false;
            if (shell)
            {
                var mats = shell.sharedMaterials; var mpb = new MaterialPropertyBlock();
                for (int i = 0; i < mats.Length && !painted; i++) if (mats[i] && mats[i].name.StartsWith("M_InteriorHouse")) { shell.GetPropertyBlock(mpb, i); painted = (mpb.GetColor("_Color") - tint).maxColorComponent < 0.01f; }
            }
            Check(painted, "wall paint shows in the plot house");
            yield return Capture("house-painted", .5f);
            SidHome.SetPaint(ctx, Color.white, true);
            // sleep in your own bed and wake up in your house, on its floor (review F1)
            var bedSpot = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Bed && SidRoom.Of(i.transform) == SidRoom.Current);
            if (Check(bedSpot, "the house has a bed to sleep in"))
            {
                int day = SidSave.State.day;
                Player.Teleport(bedSpot.transform.position + bedSpot.transform.forward * 1.2f, bedSpot.transform.eulerAngles.y + 180); yield return Wait(.4f);
                Game.Interact(bedSpot); yield return Wait(.5f);
                var sleep = SidUI.RootRT.GetComponentsInChildren<UnityEngine.UI.Button>().LastOrDefault(b => b.GetComponentsInChildren<UnityEngine.UI.Text>().Any(x => x.text == "Sleep"));
                if (Check(sleep, "the bed offers Sleep")) sleep.onClick.Invoke();
                yield return Until(() => SidSave.State.day > day && InPlay, 15); yield return Wait(1.5f);
                Check(SidSave.State.day > day, "a new day begins");
                Check(hs.InsideHouse && SidRoom.Current == hs.HouseContext.room && Player.transform.position.y > hs.HouseContext.frame.position.y - 0.5f, "you wake up inside your house, on its floor (y " + Player.transform.position.y.ToString("F1") + ")");
                yield return Capture("house-morning", .4f);
                SidSave.State.minutes = 11 * 60;
            }
            Check(hs.TestExit(), "leave the house"); yield return Until(() => !hs.InsideHouse && InPlay, 4);
        }

        IEnumerator Reload()
        {
            var hs = SidHousing.I; if (!hs || hs.Mine == null) { Check(false, "reload needs a house"); yield break; }
            string plot = hs.Owned.plotId, type = hs.Owned.type;
            var neighbors = SidSave.State.neighbors.Select(n => n.plotId + "|" + n.type + "|" + n.ownerId).OrderBy(n => n).ToList();
            var before = hs.HouseContext.items.Select(p => p.uid + "|" + p.item + "|" + p.LocalPos.ToString("F2") + "|" + p.lyaw.ToString("F0")).OrderBy(s => s).ToList();
            int cottageBefore = SidSave.State.home.Count;
            Game.SaveNow(false);
            Game.QuitToMenu(); yield return Wait(1.5f);
            Game.Continue(); yield return Until(() => InPlay && Game.Started, 30); yield return Wait(1.5f);
            Check(hs.Mine != null && hs.Owned.plotId == plot && hs.Owned.type == type, "after reload the house stands on " + plot + " (" + type + ")");
            Check(SidSave.State.activeHome == plot, "active home survives reload");
            Check(SidSave.State.neighbors.Select(n => n.plotId + "|" + n.type + "|" + n.ownerId).OrderBy(n => n).SequenceEqual(neighbors), "resident assignments survive reload unchanged");
            var after = hs.HouseContext != null ? hs.HouseContext.items.Select(p => p.uid + "|" + p.item + "|" + p.LocalPos.ToString("F2") + "|" + p.lyaw.ToString("F0")).OrderBy(s => s).ToList() : new List<string>();
            Check(after.SequenceEqual(before), "furniture identical after reload (" + after.Count + " vs " + before.Count + ")");
            var root = hs.HouseContext != null ? hs.HouseContext.furnitureRoot : null;
            int spawned = root ? root.GetComponentsInChildren<SidFurniture>(true).Length : -1;
            Check(spawned == after.Count, "each saved piece spawned exactly once (" + spawned + " objects for " + after.Count + " pieces)");
            var uids = root ? root.GetComponentsInChildren<SidFurniture>(true).Select(f => f.uid).ToList() : new List<string>();
            Check(uids.Distinct().Count() == uids.Count, "no duplicated furniture");
            Check(SidSave.State.home.Count == cottageBefore, "cottage furniture unchanged by reload");
            Check(Player.ModelId == "hero_explorer", "still Alex after reload");
        }

        /// <summary>Orbit the real play camera around a furnished plot-house interior. This catches furniture
        /// transforms or renderer state being coupled to the camera, and records four review angles plus frame pacing.</summary>
        IEnumerator FurnitureRendering()
        {
            var hs = SidHousing.I; if (!hs || hs.Mine == null || hs.HouseContext == null) { Check(false, "furniture rendering needs a house"); yield break; }
            if (!hs.InsideHouse)
            {
                Check(hs.TestEnter(), "enter the house for the furniture camera orbit");
                yield return Until(() => hs.InsideHouse && InPlay, 4); yield return Wait(1);
            }
            var ctx = hs.HouseContext;
            var pieces = SidHome.Pieces.Where(f => f && f.home == ctx).ToArray();
            if (!Check(pieces.Length >= 20, "camera orbit covers the furnished interior (" + pieces.Length + " pieces)")) yield break;

            var scales = pieces.ToDictionary(f => f, f => f.transform.localScale);
            var positions = pieces.ToDictionary(f => f, f => f.transform.position);
            var rotations = pieces.ToDictionary(f => f, f => f.transform.rotation);
            var renderers = pieces.SelectMany(f => f.GetComponentsInChildren<Renderer>(true)).Distinct().ToArray();
            var enabled = renderers.ToDictionary(r => r, r => r.enabled);
            var materials = renderers.ToDictionary(r => r, r => r.sharedMaterials);
            var bounds = renderers.ToDictionary(r => r, r => r.bounds);

            var cam = SidCamera.I; float yaw = cam.yaw, pitch = cam.pitch, distance = cam.distance; bool first = cam.firstPerson;
            cam.SetFirstPerson(false); cam.mode = SidCamera.CamMode.Follow; cam.target = Player.transform; cam.pitch = 48; cam.distance = 7;
            var frameMs = new List<float>();
            for (int i = 0; i < 12; i++) { cam.yaw = yaw + i * 5; yield return new WaitForEndOfFrame(); }   // camera/cut-away warm-up
            for (int i = 0; i < 72; i++)
            {
                float before = Time.realtimeSinceStartup;
                cam.yaw = yaw + i * 5;
                yield return new WaitForEndOfFrame();
                frameMs.Add((Time.realtimeSinceStartup - before) * 1000);
            }
            frameMs.Sort();
            float p95 = frameMs[Mathf.Clamp(Mathf.CeilToInt(frameMs.Count * .95f) - 1, 0, frameMs.Count - 1)];
            Info("furniture camera orbit p95 " + p95.ToString("F1") + " ms across " + frameMs.Count + " moving frames");
            float p99 = frameMs[Mathf.Clamp(Mathf.CeilToInt(frameMs.Count * .99f) - 1, 0, frameMs.Count - 1)];
            Info("furniture camera orbit p99 " + p99.ToString("F1") + " ms across " + frameMs.Count + " moving frames");
            Check(p95 < 33.4f, "furniture camera orbit holds at least 30 FPS at p95 (" + p95.ToString("F1") + " ms)");
            for (int i = 0; i < 4; i++) { cam.yaw = yaw + i * 90; yield return new WaitForEndOfFrame(); yield return Capture("furniture-orbit-" + (i + 1), .08f); }
            if (SidFurnitureMotionProfile.Enabled)
                yield return SidFurnitureMotionProfile.Run(pieces, folder, Info);
            if (Environment.GetCommandLineArgs().Contains("-sidneyPlantOrbitFrames"))
            {
                var plant = pieces.FirstOrDefault(f => f.item == "furn_plant_tall");
                if (plant) yield return CapturePlantOrbit(cam.cam, plant.transform.position);
                else Check(false, "plant motion audit needs a tall plant in the house");
            }

            bool stablePose = pieces.All(f => f &&
                (f.transform.localScale - scales[f]).sqrMagnitude < 1e-8f &&
                (f.transform.position - positions[f]).sqrMagnitude < 1e-8f &&
                Quaternion.Angle(f.transform.rotation, rotations[f]) < .01f);
            Check(stablePose, "camera movement never changes furniture position, rotation or authored scale");
            Check(renderers.All(r => r && r.enabled == enabled[r]), "camera movement never toggles a furniture renderer");
            Check(renderers.All(r => r && r.sharedMaterials.SequenceEqual(materials[r])), "camera movement preserves every furniture material slot");
            Check(renderers.All(r => r && (r.bounds.center - bounds[r].center).sqrMagnitude < 1e-6f && (r.bounds.size - bounds[r].size).sqrMagnitude < 1e-6f),
                "furniture render bounds remain stable through the orbit");

            var rugs = pieces.Where(f => f.mount == "rug").ToArray();
            Check(rugs.Length > 0 && rugs.All(f =>
            {
                var expected = ctx.ToWorld(f.lpos + Vector3.up * SidHome.RugRenderClearance);
                return Vector3.Distance(f.transform.position, expected) < .001f &&
                    f.GetComponentsInChildren<Renderer>(true).All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off);
            }), "rugs keep floor-depth clearance and cast no unstable paper-thin shadows");

            var shades = pieces.Where(f => f.item == "furn_floor_lamp" || f.item == "furn_table_lamp")
                .SelectMany(f => f.GetComponentsInChildren<Renderer>(true)).SelectMany(r => r.sharedMaterials)
                .Where(m => m && m.name.StartsWith("M_Lampshade")).Distinct().ToArray();
            Check(shades.Length > 0 && shades.All(m => !m.HasProperty("_Cull") || m.GetFloat("_Cull") == 0),
                "lamp shades remain complete from both sides at every camera angle");

            var foliageBlock = new MaterialPropertyBlock(); bool staticLeaves = true; int leafSlots = 0;
            foreach (var f in pieces.Where(f => f.item == "furn_plant_tall" || f.item == "furn_plant_small"))
                foreach (var r in f.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) if (mats[i] && mats[i].shader && mats[i].shader.name == "Sidney/Foliage")
                    {
                        foliageBlock.Clear(); r.GetPropertyBlock(foliageBlock, i); leafSlots++;
                        staticLeaves &= foliageBlock.GetFloat("_SidneyStaticFoliage") > .5f;
                    }
                }
            Check(leafSlots > 0 && staticLeaves, "indoor plant foliage is stable and opted out of outdoor wind");

            cam.yaw = yaw; cam.pitch = pitch; cam.distance = distance; cam.SetFirstPerson(first); cam.mode = SidCamera.CamMode.Follow; cam.Snap();
            Check(hs.TestExit(), "leave after the furniture camera orbit"); yield return Until(() => !hs.InsideHouse && InPlay, 4);
        }

        IEnumerator CapturePlantOrbit(Camera camera, Vector3 origin)
        {
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var previousPosition = camera.transform.position;
            var previousRotation = camera.transform.rotation;
            float previousFov = camera.fieldOfView;
            var rt = RenderTexture.GetTemporary(512, 512, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(512, 512, TextureFormat.RGB24, false);
            string dir = Path.Combine(folder, "plant-orbit-frames");
            Directory.CreateDirectory(dir);
            camera.targetTexture = rt;
            camera.fieldOfView = 45;
            for (int i = 0; i < 36; i++)
            {
                yield return new WaitForEndOfFrame();
                float angle = i * 10 * Mathf.Deg2Rad;
                camera.transform.position = origin + new Vector3(Mathf.Sin(angle) * 1.5f, 1.15f, Mathf.Cos(angle) * 1.5f);
                camera.transform.LookAt(origin + Vector3.up * .75f);
                camera.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(dir, "plant-" + i.ToString("000") + ".png"), image.EncodeToPNG());
            }
            camera.targetTexture = previousTarget;
            camera.transform.SetPositionAndRotation(previousPosition, previousRotation);
            camera.fieldOfView = previousFov;
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(rt);
            Destroy(image);
            Info("captured 36 consecutive in-game plant orbit frames at 512x512");
        }

        IEnumerator Cottage()
        {
            var w = SidWorld.I;
            Player.Teleport(w.homeInside, w.homeYaw); yield return Wait(1.0f);
            Check(SidHomes.Current != null && SidHomes.Current.id == "cottage", "standing in the cottage registers its home context");
            Check(SidDecor.TestBegin(), "decoration mode starts in the cottage"); yield return Wait(1.4f);
            Check(SidDecor.Active && SidDecor.Ctx != null && SidDecor.Ctx.id == "cottage", "cottage decorate context (" + SidDecor.Describe() + ")");
            yield return Capture("decorate-cottage", .8f);
            if (SidDecor.I) { SidDecor.I.TestView(1); yield return Capture("decorate-cottage-view1", 1.2f); }
            SidDecor.TestEnd(); yield return Until(() => InPlay, 3);
            Check(InPlay && SidCamera.I.mode == SidCamera.CamMode.Follow, "cottage decorate exits cleanly");
        }

        IEnumerator Weather()
        {
            var wx = SidWeather.I; if (!Check(wx, "SidWeather present")) yield break;
            var w = SidWorld.I;
            // out on the street in the sun
            Player.Teleport(new Vector3(-8, .4f, 52), 0); yield return Wait(1);
            wx.TestSetWeather(1, true); wx.TestResetDiagnostics(); yield return Wait(.5f);
            Check(wx.State == SidWeather.Phase.Clear && wx.Rain < .01f && wx.Wet < .01f, "sunny start (" + wx.Describe() + ")");
            CameraAt(new Vector3(-14, 4.2f, 62), new Vector3(-6, 1.2f, 46), 55); yield return Capture("weather-sunny", 1);
            // heavy rain from the menu path: clouds first, then rain
            wx.TestSetWeather(3, false);
            float firstRainOvercast = -1, t = 0, overAt3 = 0;
            while (t < 30 && firstRainOvercast < 0) { wx.TestFastForward(.5f); t += .5f; if (Mathf.Abs(t - 3) < .26f) overAt3 = wx.Overcast; if (wx.Rain > .02f) firstRainOvercast = wx.Overcast; }
            Check(firstRainOvercast >= .65f, "rain begins only under a closed cloud deck (overcast " + firstRainOvercast.ToString("F2") + " at " + t.ToString("F1") + " s)");
            Check(overAt3 > .1f && t > 3, "clouds gather before the rain (overcast " + overAt3.ToString("F2") + " after 3 s)");
            wx.TestFastForward(20); yield return Wait(2.5f);
            Check(wx.State == SidWeather.Phase.Raining && wx.Rain > .8f && !wx.RainedUnderClearSky, "heavy rain under a grey sky (" + wx.Describe() + ")");
            Check(wx.EmissionRate > 1500 && wx.DropsAlive > 500, "rain volume emits around the camera (" + wx.EmissionRate.ToString("F0") + "/s, " + wx.DropsAlive + " drops)");
            wx.TestFastForward(90); yield return Wait(1);
            Check(wx.Wet > .7f && wx.Puddle > .3f, "streets wet and puddles forming (wet " + wx.Wet.ToString("F2") + ", puddles " + wx.Puddle.ToString("F2") + ")");
            CameraAt(new Vector3(-14, 4.2f, 62), new Vector3(-6, 1.2f, 46), 55); yield return Capture("weather-heavy-rain", 1.5f);
            CameraAt(new Vector3(-10, 1.7f, 56), new Vector3(-6, .2f, 47), 55); yield return Capture("weather-puddles", 1.0f);
            // indoors: no rain inside, weather kept
            var hs = SidHousing.I;
            if (hs && hs.Mine != null)
            {
                Check(hs.TestEnter(), "go home in the rain"); yield return Until(() => hs.InsideHouse && InPlay, 4); yield return Wait(1.2f);
                Check(wx.InRoom && wx.EmissionRate == 0 && wx.DropsAlive == 0, "no rain inside the house (" + wx.Describe() + ")");
                Check(w.rain > .6f, "outdoor weather state preserved while inside");
                yield return Capture("house-during-rain", .6f);
                Check(hs.TestExit(), "back out into the rain"); yield return Until(() => !hs.InsideHouse && InPlay, 4); yield return Wait(1.5f);
                Check(!wx.InRoom && wx.EmissionRate > 1500 && wx.DropsAlive > 300, "rain resumes at once outside (" + wx.DropsAlive + " drops)");
            }
            // sunny again: rain stops, clouds clear, puddles dry last
            wx.TestSetWeather(1, false);
            wx.TestFastForward(15);
            Check(wx.Rain < .05f, "rain stops (" + wx.Describe() + ")");
            wx.TestFastForward(300); yield return Wait(.5f);
            Check(wx.State == SidWeather.Phase.Clear && wx.Wet < .05f && wx.Puddle < .05f && wx.Overcast < .2f, "sky clears and streets dry (" + wx.Describe() + ")");
            Check(!wx.RainedUnderClearSky, "it never rained under a clear sky");
            CameraAt(new Vector3(-14, 4.2f, 62), new Vector3(-6, 1.2f, 46), 55); yield return Capture("weather-after", 1);
        }

        IEnumerator Npcs()
        {
            Player.Teleport(new Vector3(-8, .4f, 52), 0); yield return Wait(1);
            // off camera, animators skip their bone updates (CullUpdateTransforms) and the feet ride along with the root,
            // which reads as 100% "slide": measure with every sampled body animating
            var culling = new List<(Animator a, AnimatorCullingMode m)>();
            foreach (var m in SidNpcMotor.All)
            {
                var an = m ? m.GetComponentInChildren<Animator>() : null;
                if (an) { culling.Add((an, an.cullingMode)); an.cullingMode = AnimatorCullingMode.AlwaysAnimate; }
            }
            SidNpcMotor.SetSampling(true);
            // a moment standing still first, so each body's ball-of-foot contact point is taken with its feet flat
            foreach (var m in SidNpcMotor.All) if (m) m.hold = true;
            yield return Wait(2.5f);
            foreach (var m in SidNpcMotor.All) if (m) m.hold = false;
            yield return Wait(8);                                   // walking again: each body learns its stride
            foreach (var m in SidNpcMotor.All) if (m) m.ResetSlide();
            yield return Wait(20);
            SidNpcMotor.SetSampling(false);
            foreach (var (an, mode) in culling) if (an) an.cullingMode = mode;
            Info("npc metrics\n" + SidNpcMotor.Report());
            var sampled = SidNpcMotor.All.Where(m => m && m.metrics.walkFrames + m.metrics.standFrames > 30).ToList();
            Check(sampled.Count >= 6, "NPCs sampled (" + sampled.Count + ")");
            var walkers = sampled.Where(m => m.metrics.walkFrames > 60 && m.BallKnown).ToList();
            float walked = walkers.Sum(m => m.SampledWalkDistance);
            bool sufficientWalk = walkers.Count >= 3 && walked >= 3f;
            Check(sufficientWalk, "walking sample covers at least three bodies and three metres (" + walkers.Count + " walkers, " + walked.ToString("F2") + " m)");
            if (sufficientWalk)
            {
                // skating you can see: the planted foot's net forward slip (to-and-fro foot IK jitter cancels out)
                // Ratios need their actual distance denominators: a one-second walk must
                // not have the same weight as a twenty-second walk. Keep each body's
                // absolute net slip, so different walkers cannot cancel each other out.
                float net = walkers.Sum(m => m.metrics.netSlideRatio * m.SampledWalkDistance) / walked;
                float gross = walkers.Sum(m => m.metrics.slideRatio * m.SampledWalkDistance) / walked;
                Check(net < .08f, "walk cycle matches ground speed (distance-weighted net skate " + (net * 100).ToString("F1") + "% of distance; gross foot movement incl. jitter " + (gross * 100).ToString("F1") + "%; " + walkers.Count + " visible walkers, " + walked.ToString("F2") + " m measured)");
            }
            float worstClear = sampled.Count > 0 ? sampled.Min(m => Mathf.Min(m.metrics.clearanceL, m.metrics.clearanceR)) : 0;
            Info("worst hand clearance " + worstClear.ToString("F3") + " m");
            float worstGround = sampled.Count > 0 ? sampled.Max(m => Mathf.Abs(m.metrics.groundOffset)) : 0;
            Check(worstGround < .08f, "NPC feet on the ground (worst " + worstGround.ToString("F3") + " m)");
            // the planted foot, seen from the side: a fixed camera at foot height beside a walking neighbour, 8 frames 0.07 s
            // apart; a planted foot stays at the same spot in every frame while the body passes over it
            // (the nearest walker with a clear view of its feet from one side: a wall between the camera and the feet shows nothing)
            SidNpcMotor walker = null; Vector3 at = default, camPos = default, vel = default;
            foreach (var m in SidNpcMotor.All.Where(m => m && m.body && m.Cruise < 1f && m.GetComponent<UnityEngine.AI.NavMeshAgent>() && m.GetComponent<UnityEngine.AI.NavMeshAgent>().velocity.magnitude > 0.3f)
                .OrderBy(m => Vector3.Distance(m.transform.position, Player.transform.position)))
            {
                var v = m.GetComponent<UnityEngine.AI.NavMeshAgent>().velocity; v.y = 0;
                var a0 = m.transform.position + v * 0.25f;
                foreach (float s in new[] { 1f, -1f })
                {
                    var c = a0 + Vector3.Cross(Vector3.up, v.normalized) * s * 2.2f + Vector3.up * 0.45f;
                    // both ways (a cast that starts inside a wall doesn't see it), passing through the walker's own colliders
                    var feet = a0 + Vector3.up * 0.3f; float len = Vector3.Distance(feet, c);
                    bool Blocked(Vector3 from, Vector3 to) => Physics.RaycastAll(from, to - from, len, ~((1 << 2) | (1 << 4)), QueryTriggerInteraction.Ignore)
                        .Any(h => !h.transform.IsChildOf(m.transform));
                    if (!Blocked(feet, c) && !Blocked(c, feet)) { walker = m; at = a0; camPos = c; vel = v; break; }
                }
                if (walker) break;
            }
            if (walker)
            {
                var an = walker.body.animator; var keep = an.cullingMode; an.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                Info("foot strip: " + walker.name + " at " + vel.magnitude.ToString("0.00") + " m/s, animator speed " + an.speed.ToString("0.00"));
                for (int i = 0; i < 8; i++) { CameraAt(camPos, at + Vector3.up * 0.3f, 40); yield return Capture("npc-feet-" + i, i == 0 ? .05f : .07f); }
                an.cullingMode = keep;
            }
            // close-ups of idle NPCs (arms) - a cast member, a townsperson and a Meshy neighbour
            foreach (var id in new[] { "nora", "folk_3", "poppy", "cedar" })
            {
                var npc = SidNPC.All.FirstOrDefault(n => n.castId == id);
                if (!npc || !npc.body) continue;
                var p = npc.transform.position; var f = npc.transform.forward;
                CameraAt(p + f * 2.6f + Vector3.up * 1.0f, p + Vector3.up * .75f, 36); yield return Capture("npc-" + id, 1.2f);
            }
            CameraAt(new Vector3(-14, 3.0f, 60), new Vector3(-6, .8f, 46), 50); yield return Capture("npc-street-life", 1.0f);
        }

        IEnumerator Wardrobe()
        {
            Check(SidCharacterCatalog.Instance && SidCharacterCatalog.Wearable.Count >= 20, "character catalog installed (" + SidCharacterCatalog.Wearable.Count + " wearable looks)");
            Check(SidCharacterCatalog.Wearable.Count > 0 && SidCharacterCatalog.Wearable[0].id == "hero_explorer", "Alex is the first look");
            Check(!SidCharacterCatalog.IsWearable("hero_boy") && !SidCharacterCatalog.IsWearable("hero_girl") && !SidCharacterCatalog.IsWearable("buddy"), "Leo, Mia and the dog are not offered");
            Player.Teleport(new Vector3(-8, .4f, 52), 180); yield return Wait(.8f);
            var pos = Player.transform.position; float yaw = Player.transform.eulerAngles.y;
            Check(SidWardrobe.TestOpen(), "wardrobe opens"); yield return Wait(1.0f);
            Check(SidWardrobe.TileCount >= 20, "wardrobe shows the catalog (" + SidWardrobe.TileCount + " tiles)");
            yield return Capture("wardrobe", .6f);
            var tryId = SidCharacterCatalog.Wearable.Select(e => e.id).FirstOrDefault(id => id.StartsWith("folk_")) ?? "nora";
            Check(SidWardrobe.TestTryOn(tryId), "try on " + tryId); yield return Wait(1.0f);
            Check(SidWardrobe.Previewing == tryId && Player.ModelId == tryId, "preview wears " + tryId + " (" + Player.ModelId + ")");
            yield return Capture("wardrobe-try-on", .6f);
            SidWardrobe.TestCancel(); yield return Until(() => !SidWardrobe.IsOpen && InPlay, 3); yield return Wait(.4f);
            Check(Player.ModelId == "hero_explorer", "cancel restores Alex");
            // wear a Meshy neighbour and check the body works like Alex
            foreach (var id in new[] { "poppy", tryId })
            {
                Check(Player.TestWear(id), "wear " + id + (Player.LastModelError != null ? " (" + Player.LastModelError + ")" : "")); yield return Wait(.8f);
                var b = Player.body;
                Check(b && b.castId == id && b.animator && b.animator.isHuman && b.animator.avatar.isValid && b.animator.runtimeAnimatorController, id + " has a valid humanoid animator");
                Check(Vector3.Distance(Player.transform.position, pos) < .3f && Mathf.Abs(Mathf.DeltaAngle(Player.transform.eulerAngles.y, yaw)) < 2, id + " keeps position and facing");
                var animator = b.animator; var leg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                bool playerEnabled = Player.enabled; var culling = animator.cullingMode; float rate = animator.speed;
                float turn = 0, peakInput = 0;
                Info(id + " controlled rig-animation check; keyboard movement is not exercised by this fixture");
                try
                {
                    // A stationary enabled player writes Speed=0 every Update. A hidden test window
                    // also culls bone updates. Isolate the worn rig and evaluate its real controller.
                    Player.enabled = false; animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; animator.speed = 1;
                    b.CancelAction(); animator.Play("Locomotion", 0, 0); animator.Update(0);
                    var r0 = leg.localRotation;
                    float until = Time.realtimeSinceStartup + 1.2f;
                    while (Time.realtimeSinceStartup < until)
                    {
                        b.Move(1.5f); yield return null;
                        peakInput = Mathf.Max(peakInput, animator.GetFloat("Speed"));
                        turn = Mathf.Max(turn, Quaternion.Angle(r0, leg.localRotation));
                    }
                }
                finally
                {
                    b.Move(0); animator.SetFloat("Speed", 0); animator.speed = rate; animator.cullingMode = culling;
                    Player.enabled = playerEnabled;
                }
                Check(peakInput > 1.2f, id + " rig receives sustained walking input (" + peakInput.ToString("F2") + " m/s)");
                Check(turn > 8, id + " controlled walk animation drives the legs (" + turn.ToString("F0") + " deg)");
                Check(Player.GetComponent<CharacterController>() && Player.GetComponent<CharacterController>().enabled, id + " keeps the player controller");
                CameraAt(Player.transform.position + Player.transform.forward * 2.8f + Vector3.up * 1.1f, Player.transform.position + Vector3.up * .8f, 38);
                yield return Capture("wearing-" + id, .8f);
                SidCamera.I.mode = SidCamera.CamMode.Follow;
            }
            Check(SidSave.Load() && SidLooks.ModelId(SidSave.State.look) == tryId, "chosen look is saved (" + SidLooks.ModelId(SidSave.State.look) + ")");
            Check(Player.TestWear("hero_explorer"), "back to Alex"); yield return Wait(.5f);
        }

        IEnumerator Environment_()
        {
            SidFoliageFade.Rescan(); yield return null;
            yield return SidEnvSweep.Run(40, l => { });
            var env = SidEnvSweep.Last;
            Check(env != null && env.Pass, "environment sweep: no hidden buildings, camera never inside geometry (" + (env != null ? env.ToString() : "did not run") + ")");
            if (env != null) foreach (var l in env.lines.Take(30)) Info("env " + l);
            Check(!SidFoliageFade.Hidden.Any(r => r && SidFoliage.UnderBuilding(r.transform)), "foliage fade never hides a building part");
            // a building corner and an eave from close up
            var b = SidEnvSweep.Buildings().FirstOrDefault();
            if (b) { var p = b.position; CameraAt(p + b.forward * 1.6f + b.right * 3.5f + Vector3.up * 2.2f, p + Vector3.up * 2.4f, 60); yield return Capture("building-close", 1.2f); }
            if (SidCamera.I) SidCamera.I.mode = SidCamera.CamMode.Follow;
        }

        IEnumerator Regressions()
        {
            // a shop door still works (enter + leave)
            var doors = SidInteractable.All.Where(i => i && i.kind == SidKind.Door && i.interior && i.target && SidRoom.Of(i.target)).ToList();
            var shopDoor = doors.FirstOrDefault(d => d.label != null && d.label.Contains("Bakery")) ?? doors.FirstOrDefault();
            if (Check(shopDoor, "a shop door exists (" + doors.Count + " doors)"))
            {
                Player.Teleport(shopDoor.transform.position + shopDoor.transform.forward * 1.2f - Vector3.up * .9f, shopDoor.transform.eulerAngles.y + 180); yield return Wait(.6f);
                Game.Interact(shopDoor); yield return Until(() => SidRoom.Current != null && InPlay, 4); yield return Wait(.3f);
                Check(SidRoom.Current != null && Player.InInterior, "walk into " + shopDoor.label);
                yield return Capture("shop-interior", .6f);
                var exit = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && !i.interior && i.target && SidRoom.Of(i.transform) == SidRoom.Current);
                if (Check(exit, "the shop has a way out"))
                {
                    Game.Interact(exit); yield return Until(() => SidRoom.Current == null && InPlay, 4); yield return Wait(.3f);
                    Check(SidRoom.Current == null && !Player.InInterior, "back on the street");
                }
            }
            // talk to a neighbour
            var npc = SidNPC.All.FirstOrDefault(n => n && n.talkPoint && !n.atHome);
            if (npc)
            {
                Player.Teleport(npc.transform.position + npc.transform.forward * 1.6f, npc.transform.eulerAngles.y + 180); yield return Wait(.4f);
                Game.Interact(npc.talkPoint); yield return Wait(.6f);
                Check(SidDialogue.IsOpen, "talking to " + npc.castId + " opens the conversation");
                yield return Capture("conversation", .6f);
                Check(SidWindows.Escape() || !SidDialogue.IsOpen, "Esc closes the conversation"); yield return Wait(.5f);
                if (SidDialogue.IsOpen) SidDialogue.Close();
                yield return Until(() => InPlay, 3);
            }
            // Esc: pause menu opens and closes
            SidWindows.Escape(); yield return Wait(.4f);
            Check(Game.Mode == SidGame.GameMode.Paused, "Esc opens the pause menu");
            yield return Capture("pause", .3f);
            SidWindows.Escape(); yield return Until(() => InPlay, 2);
            Check(InPlay, "Esc again resumes play");
            // frame time on the street (informational; the window may be minimised)
            Player.Teleport(new Vector3(-8, .4f, 52), 0); yield return Wait(1);
            float sum = 0; int n = 0; float end = Time.realtimeSinceStartup + 3;
            while (Time.realtimeSinceStartup < end) { sum += Time.unscaledDeltaTime; n++; yield return null; }
            Info("street frame time " + (sum / Mathf.Max(1, n) * 1000).ToString("F1") + " ms over " + n + " frames (capped)");
        }
    }
}
