using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in rendered regression tour. All saves are isolated by SidSave.</summary>
    public sealed class SidPolishAudit : MonoBehaviour
    {
        readonly List<string> results = new List<string>();
        string folder;
        int failures, errors;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Environment.GetCommandLineArgs().Contains("-sidneyPolishAudit") || Environment.GetCommandLineArgs().Contains("-sidneyImportedHeroAudit")
                || (SidSave.Arg("-sidneyUiCopyAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                || SidSave.Arg("-sidneyTitleAudit") != null) new GameObject("Polish audit").AddComponent<SidPolishAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "Reports", "Sidney", Environment.GetCommandLineArgs().Contains("-sidneyImportedHeroAudit") ? "ImportedHeroAudit" : "PolishAudit"));
            if (SidSave.Arg("-sidneyUiCopyAudit") != null) folder = Path.GetFullPath(SidSave.Arg("-sidneyUiCopyAudit"));
            if (SidSave.Arg("-sidneyTitleAudit") != null) folder = Path.GetFullPath(SidSave.Arg("-sidneyTitleAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += OnLog;
            StartCoroutine(Run());
        }
        void OnLog(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; results.Add("ERROR " + message);
        }
        void Check(bool ok, string name)
        {
            results.Add((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
        }
        IEnumerator Capture(string name, float delay = 0.4f)
        {
            yield return new WaitForSecondsRealtime(delay);
            yield return new WaitForEndOfFrame();
            var screenshot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), screenshot.EncodeToPNG());
            Destroy(screenshot);
            yield return null;
        }
        void CameraAt(Vector3 pos, Vector3 look, float fov = 50)
        {
            SidCamera.I.Shot(pos, look, fov);
            SidCamera.I.transform.position = pos;
            SidCamera.I.transform.LookAt(look);
            SidCamera.I.cam.fieldOfView = fov;
        }
        void CheckText(string context)
        {
            Canvas.ForceUpdateCanvases();
            int tooTall = 0;
            foreach (var t in SidUI.RootRT.GetComponentsInChildren<Text>())
            {
                if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text) || t.GetComponentInParent<Mask>() && t.name.Contains("Map label")) continue;
                if (t.verticalOverflow == VerticalWrapMode.Truncate) continue;
                if (t.rectTransform.rect.width < 5 || t.rectTransform.rect.height < 5) continue;
                if (t.preferredHeight > t.rectTransform.rect.height + 3)
                {
                    results.Add("TEXT " + context + " " + t.text.Replace('\n', ' ').Substring(0, Mathf.Min(70, t.text.Length)) + " preferred=" + t.preferredHeight + " rect=" + t.rectTransform.rect.height);
                    tooTall++;
                }
            }
            Check(tooTall == 0, context + " text fits assigned rows (" + tooTall + " overflow)");
            foreach (var fit in FindObjectsByType<SidScreenFit>())
            {
                var corners = new Vector3[4]; ((RectTransform)fit.transform).GetWorldCorners(corners);
                Check(corners.All(p => p.x >= -1 && p.y >= -1 && p.x <= Screen.width + 1 && p.y <= Screen.height + 1), context + " popup stays on screen");
            }
        }
        bool Shows(string text) => SidUI.RootRT.GetComponentsInChildren<Text>().Any(t => t.isActiveAndEnabled && t.text == text);

        IEnumerator UiCopyTour()
        {
            Screen.SetResolution(1600, 900, false);
            yield return new WaitForSecondsRealtime(1);
            SidMenu.ShowMain();
            yield return Capture("01-main-menu", 1);
            Check(Shows("New life in Sidney") && Shows("Visit a friend (co-op)"), "main buttons use sentence case and retain Sidney");
            Check(Shows("A cozy life by the sea  \u00b7  Sidney, British Columbia"), "ribbon starts with A and retains place names");
            CheckText("main menu");
            SidUI.RootRT.GetComponentsInChildren<Button>().First(b => b.GetComponentsInChildren<Text>().Any(t => t.text == "Settings")).onClick.Invoke();
            yield return Capture("02-settings"); CheckText("settings");
            Check(Shows("Comfort & accessibility") && Shows("Voice chat"), "settings headings and labels use sentence case");
            SidMenu.Back(); yield return null;
            SidMenu.ShowCreator(); yield return Capture("03-new-life"); CheckText("new life");
            var input = SidUI.RootRT.GetComponentInChildren<InputField>();
            input.text = "Ada McKenzie";
            var begin = SidUI.RootRT.GetComponentsInChildren<Button>().First(b => b.GetComponentsInChildren<Text>().Any(t => t.text == "Begin your new life"));
            begin.onClick.Invoke();
            float deadline = Time.realtimeSinceStartup + 40;
            while (!SidGame.I.Started && Time.realtimeSinceStartup < deadline) yield return null;
            Check(SidGame.I.Started, "new life begins from the real menu");
            if (SidGame.I.Started)
            {
                yield return new WaitForSecondsRealtime(2);
                Check(SidSave.Settings.playerName == "Ada McKenzie", "player-entered name casing is preserved");
                SidWorld.I.clockRunning = false; SidSave.State.minutes = 720;
                var housing = SidHousing.I;
                var plot = housing.plots.First(p => housing.IsFree(p.id));
                SidGame.I.Interact(housing.View(plot).prompt);
                yield return Capture("04-choose-home"); CheckText("choose home");
                Check(Shows("Choose your home"), "house-selection heading uses sentence case");
                Check(SidHousingClaim.Current && SidHousingClaim.Current.TestConfirm(), "house selection still confirms");
                deadline = Time.realtimeSinceStartup + 30;
                while ((housing.Mine == null || housing.Building) && Time.realtimeSinceStartup < deadline) yield return null;
                Check(housing.Mine != null && !housing.Building, "home creation completes");
                SidSave.State.SetFlag("read_letter");
                yield return new WaitForSecondsRealtime(2);
                SidPhone.Open("journal");
                yield return Capture("05-journal"); CheckText("journal");
                Check(Shows("Settling in") && Shows("Find Nora by the Beacon Park Bandshell"), "journal preserves Nora and the full landmark name");
                SidPhone.Open("map");
                yield return Capture("06-map"); CheckText("map");
                Check(Shows("Current goal") && Shows("Find Nora by the Beacon Park Bandshell"), "map uses the same goal wording and sentence-case headings");
                Check(Shows("Bevan Avenue") && Shows("Beacon Avenue shops"), "destination buttons use sentence case and retain the avenues' proper names");
                SidPhone.Open("actions"); yield return Capture("07-actions"); CheckText("actions");
                SidPhone.Close(); yield return null;
                SidWindows.Controls(); yield return Capture("08-controls"); CheckText("controls");
                Check(Shows("Walking around") && Shows("W A S D") && Shows("E / F"), "control headings use sentence case while key names stay intact");
                SidWindows.CloseAll(); yield return null;
                SidWindows.Shop("supplies", null); yield return Capture("09-shop"); CheckText("shop");
                Check(Shows("Needle & Thread"), "shop's proper name is preserved");
                SidWindows.CloseAll(); yield return null;
                SidWindows.Kitchen(); yield return Capture("10-kitchen"); CheckText("kitchen");
                Check(Shows("Your kitchen"), "kitchen heading uses sentence case");
                SidWindows.CloseAll(); yield return null;
                SidCafe.Open(); yield return Capture("11-cafe"); CheckText("cafe");
                Check(Shows("Behind the counter") && Shows("In the cup") && Shows("Earl Grey"), "activity UI preserves Earl Grey while common headings use sentence case");
                SidMini.Active.Quit(); yield return null;
                SidGame.I.SaveNow(false); SidGame.I.QuitToMenu();
                yield return Capture("12-returning-menu", 1);
                Check(Shows("Continue") && Shows("New life in Sidney"), "returning players see the same default button casing");
                SidGame.I.Continue(); deadline = Time.realtimeSinceStartup + 40;
                while (!SidGame.I.Started && Time.realtimeSinceStartup < deadline) yield return null;
                Check(SidGame.I.Started && SidQuests.Current().title != "Settling in", "no story goal appears after save/reload");
            }
            Check(errors == 0, "no Unity errors during UI copy tour");
            results.Add("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }

        /// <summary>The title screen across window shapes and text sizes: the tagline stays on one line in its ribbon,
        /// every button stays on screen, and the buttons still open what they open.</summary>
        IEnumerator TitleTour()
        {
            Text Tagline() => SidUI.RootRT.GetComponentsInChildren<Text>().FirstOrDefault(t => t.isActiveAndEnabled && t.text.StartsWith("A cozy life"));
            Button Find(string label) => SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b => b.isActiveAndEnabled && b.GetComponentsInChildren<Text>().Any(t => t.text == label));
            foreach (var layout in new[] { (w: 1600, h: 900, scale: 1f), (w: 1600, h: 900, scale: 1.4f), (w: 1280, h: 720, scale: 1.2f), (w: 1024, h: 768, scale: 1.4f),
                (w: 1280, h: 1024, scale: 1f), (w: 1600, h: 686, scale: 1.4f), (w: 960, h: 540, scale: 0.8f) })
            {
                Screen.SetResolution(layout.w, layout.h, false);
                SidSave.Settings.textScale = layout.scale; SidGame.ApplySettings();
                yield return new WaitForSecondsRealtime(0.6f);
                SidMenu.ShowMain();
                string label = "title-" + layout.w + "x" + layout.h + "-text" + layout.scale.ToString("0.0");
                yield return Capture(label, 1);
                CheckText(label);
                var tag = Tagline();
                Check(tag && tag.cachedTextGenerator.lineCount == 1, label + " tagline stays on one line");
                var ribbon = tag ? (RectTransform)tag.transform.parent : null;
                Check(ribbon && tag.preferredWidth <= ribbon.rect.width, label + " tagline is no wider than its ribbon");
                var buttons = SidUI.RootRT.GetComponentsInChildren<Button>().Where(b => b.isActiveAndEnabled).ToArray();
                Check(buttons.Length >= 3, label + " shows the title buttons: Play, Settings, Quit (" + buttons.Length + ")");
                foreach (var b in buttons)
                {
                    var corners = new Vector3[4]; ((RectTransform)b.transform).GetWorldCorners(corners);
                    Check(corners.All(p => p.x >= -1 && p.y >= -1 && p.x <= Screen.width + 1 && p.y <= Screen.height + 1), label + " " + b.name + " stays on screen");
                }
            }
            Screen.SetResolution(1600, 900, false); SidSave.Settings.textScale = 1; SidGame.ApplySettings();
            yield return new WaitForSecondsRealtime(0.6f);
            SidMenu.ShowMain(); yield return null;
            int before = Tagline() ? Tagline().fontSize : 0;
            Find("Settings")?.onClick.Invoke(); yield return new WaitForSecondsRealtime(0.4f);
            Check(Shows("Comfort & accessibility"), "title Settings opens settings");
            SidSave.Settings.textScale = 1.4f;
            SidMenu.Back(); yield return new WaitForSecondsRealtime(0.4f);
            Check(Tagline() && Tagline().fontSize > before && Tagline().cachedTextGenerator.lineCount == 1, "a larger text size re-lays the title on closing settings, still on one line");
            yield return Capture("title-after-text-size", 0.6f);
            SidSave.Settings.textScale = 1; SidGame.ApplySettings(); SidMenu.RefreshMain(); yield return null;
            Find("Play")?.onClick.Invoke(); yield return new WaitForSecondsRealtime(0.4f);
            Check(Shows("Find a town") && Find("New life in Sidney"), "title Play opens the Play window, online first");
            yield return Capture("title-play-window", 0.4f);
            Find("New life in Sidney")?.onClick.Invoke(); yield return new WaitForSecondsRealtime(0.6f);
            Check(Shows("Who's moving to Sidney?"), "title New life opens the creator");
            yield return Capture("title-new-life");
            SidMenu.Back(); yield return new WaitForSecondsRealtime(0.4f);
            Check(Find("Quit") && Find("Play"), "Back returns to the title with its buttons");
            Check(errors == 0, "no Unity errors during title tour");
            results.Add("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }

        /// <summary>-sceneOnly: review captures of the title in both hero poses (with clean plates), at other screen
        /// shapes, and the creator that follows it.</summary>
        IEnumerator TitleSceneTour()
        {
            Screen.SetResolution(1600, 900, false); yield return new WaitForSecondsRealtime(1);
            var stage = SidMenuStage.I;
            foreach (var pose in new[] { SidMenuStage.Pose.Sit, SidMenuStage.Pose.Stand })
            {
                SidMenu.ShowMain(); stage.ShowTitle(SidSave.Settings.modelId, pose);
                yield return Capture("title-intro-" + pose, 0.5f);
                yield return Capture("title-" + pose, 3.5f);
                SidUI.Root.enabled = false; yield return Capture("plate-" + pose, 0.1f); SidUI.Root.enabled = true;
            }
            foreach (var res in new[] { new Vector2Int(1024, 768), new Vector2Int(1600, 686) })
            {
                Screen.SetResolution(res.x, res.y, false); yield return new WaitForSecondsRealtime(0.6f);
                SidMenu.ShowMain(); stage.ShowTitle(SidSave.Settings.modelId, SidMenuStage.Pose.Sit);
                yield return Capture("title-" + res.x + "x" + res.y, 3.5f);
            }
            Screen.SetResolution(1600, 900, false); yield return new WaitForSecondsRealtime(0.6f);
            SidMenu.ShowMain(); yield return new WaitForSecondsRealtime(0.5f);
            SidMenu.ShowCreator(); yield return Capture("creator", 3);
            results.Add("RESULT PASS captures only");
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
            Application.Quit(0);
        }

        /// <summary>-motion: the title hero's movement in both poses, looking for pops: a frame where the head, a hand, the
        /// hips or the camera suddenly changes speed (a snap a blend should have smoothed).  Runs in real time, so the
        /// animation and the menu's own (unscaled) clocks agree, with each frame's step measured by its own length.</summary>
        IEnumerator TitleMotionTour()
        {
            Screen.SetResolution(1280, 720, false); yield return new WaitForSecondsRealtime(1);
            var stage = SidMenuStage.I;
            var names = new[] { "Locomotion", "Sit", "SitEnter", "SitExit", "Wave", "Cheer", "Talk", "SitTalk" }.ToDictionary(Animator.StringToHash, n => n);
            float seconds = SidSave.Arg("-motionSeconds") != null ? float.Parse(SidSave.Arg("-motionSeconds")) : 60;
            string[] part = { "head", "left hand", "right hand", "hips", "camera", "head turn", "camera turn" };
            // m/s² for the positions, °/s² for the turns: a waving hand is quick, the camera should glide
            float[] limit = { 35, 70, 70, 35, 15, 4500, 900 };
            foreach (var pose in new[] { SidMenuStage.Pose.Sit, SidMenuStage.Pose.Stand })
            {
                SidMenu.ShowMain(); stage.ShowTitle(SidSave.Settings.modelId, pose);
                var h = stage.Shown; var a = h.animator; var cam = SidCamera.I.transform;
                var bones = new[] { a.GetBoneTransform(HumanBodyBones.Head), a.GetBoneTransform(HumanBodyBones.LeftHand), a.GetBoneTransform(HumanBodyBones.RightHand), a.GetBoneTransform(HumanBodyBones.Hips), cam };
                var p = new Vector3[bones.Length, 3]; var q = new Quaternion[2, 3]; var dt = new float[3];
                var csv = new List<string> { "frame,time,dt,state,gazeAtCamera," + string.Join(",", part.Select(n => n.Replace(' ', '_'))) };
                var worst = new float[part.Length]; var worstAt = new string[part.Length]; var pops = new int[part.Length];
                int hitches = 0; float start = Time.unscaledTime;
                for (int f = 0; Time.unscaledTime - start < seconds; f++)
                {
                    yield return new WaitForEndOfFrame();
                    dt[2] = dt[1]; dt[1] = dt[0]; dt[0] = Time.unscaledDeltaTime;
                    for (int b = 0; b < bones.Length; b++) { p[b, 2] = p[b, 1]; p[b, 1] = p[b, 0]; p[b, 0] = bones[b].position; }
                    for (int k = 0; k < 2; k++) { var r = (k == 0 ? bones[0] : cam).rotation; q[k, 2] = q[k, 1]; q[k, 1] = q[k, 0]; q[k, 0] = r; }
                    if (f < 3) continue;
                    // a slow frame (the game hitching, not the animation) isn't judged
                    if (Mathf.Abs(dt[0] - dt[1]) > 0.35f * dt[1]) { hitches++; continue; }
                    var st = a.GetCurrentAnimatorStateInfo(0);
                    string state = (names.TryGetValue(st.shortNameHash, out var sn) ? sn : st.shortNameHash.ToString()) + (a.IsInTransition(0) ? ">" + (names.TryGetValue(a.GetNextAnimatorStateInfo(0).shortNameHash, out var nn) ? nn : "?") : "");
                    var row = new List<string>();
                    float span = (dt[0] + dt[1]) * 0.5f;
                    for (int b = 0; b < part.Length; b++)
                    {
                        float v;
                        if (b < bones.Length) v = ((p[b, 0] - p[b, 1]) / dt[0] - (p[b, 1] - p[b, 2]) / dt[1]).magnitude / span;
                        else
                        {
                            int k = b - bones.Length;
                            (q[k, 0] * Quaternion.Inverse(q[k, 1])).ToAngleAxis(out var a0, out var x0); (q[k, 1] * Quaternion.Inverse(q[k, 2])).ToAngleAxis(out var a1, out var x1);
                            if (a0 > 180) a0 -= 360; if (a1 > 180) a1 -= 360;
                            v = (x0 * a0 / dt[0] - x1 * a1 / dt[1]).magnitude / span;
                        }
                        row.Add(v.ToString("0.0"));
                        if (v > limit[b]) pops[b]++;
                        if (v > worst[b]) { worst[b] = v; worstAt[b] = (Time.unscaledTime - start).ToString("0.00") + "s " + state; }
                    }
                    csv.Add(f + "," + (Time.unscaledTime - start).ToString("0.000") + "," + dt[0].ToString("0.0000") + "," + state + "," + stage.GazeAtCamera + "," + string.Join(",", row));
                }
                File.WriteAllLines(Path.Combine(folder, "motion-" + pose + ".csv"), csv);
                results.Add("INFO " + pose + " frames skipped as hitches: " + hitches);
                for (int b = 0; b < part.Length; b++)
                {
                    results.Add("INFO " + pose + " " + part[b] + ": worst " + worst[b].ToString("0") + (b < bones.Length ? " m/s2" : " deg/s2") + " at " + worstAt[b] + ", pops " + pops[b]);
                    Check(pops[b] == 0, pose + " " + part[b] + " moves without pops");
                }
            }
            Check(errors == 0, "no Unity errors during title motion tour");
            results.Add("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }

        /// <summary>-fullscreen (launch it fullscreen at less than the monitor's size): the game fills the monitor, and the
        /// settings toggle goes windowed and back.</summary>
        IEnumerator FullscreenCheck()
        {
            var d = Screen.mainWindowDisplayInfo;
            string Now() => Screen.width + "x" + Screen.height + " " + Screen.fullScreenMode + " on a " + d.width + "x" + d.height + " display";
            results.Add("INFO launched at " + Now());
            yield return new WaitForSecondsRealtime(2);
            Check(Screen.width == d.width && Screen.height == d.height && Screen.fullScreenMode == FullScreenMode.FullScreenWindow, "fullscreen fills the display (" + Now() + ")");
            yield return Capture("fullscreen", 0.2f);
            SidGame.SetFullscreen(false); yield return new WaitForSecondsRealtime(2);
            Check(Screen.fullScreenMode == FullScreenMode.Windowed && Screen.width < d.width, "the toggle goes windowed (" + Now() + ")");
            SidGame.SetFullscreen(true); yield return new WaitForSecondsRealtime(2);
            Check(Screen.width == d.width && Screen.height == d.height && Screen.fullScreenMode == FullScreenMode.FullScreenWindow, "and back to fullscreen filling the display (" + Now() + ")");
            Check(errors == 0, "no Unity errors during fullscreen check");
            results.Add("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(3);
            if (SidSave.Arg("-sidneyUiCopyAudit") != null) { yield return UiCopyTour(); yield break; }
            if (SidSave.Arg("-sidneyTitleAudit") != null)
            {
                var args = Environment.GetCommandLineArgs();
                yield return args.Contains("-fullscreen") ? FullscreenCheck() : args.Contains("-motion") ? TitleMotionTour() : args.Contains("-sceneOnly") ? TitleSceneTour() : TitleTour(); yield break;
            }
            var game = SidGame.I;
            bool imported = Environment.GetCommandLineArgs().Contains("-sidneyImportedHeroAudit");
            if (imported)
            {
                Screen.SetResolution(1600,900,false); yield return new WaitForSecondsRealtime(1);
                SidMenu.ShowCreator(); yield return new WaitForSecondsRealtime(1);
                // Update 2.0: Alex is the one starting hero; other looks come from the wardrobe catalog
                Check(SidLooks.Heroes.Length == 1 && SidPlayer.I.heroes.Length == 1 && SidPlayer.I.heroes[0].castId == "hero_explorer", "Alex is the only built-in playable hero");
                Check(SidMenuStage.I && SidMenuStage.I.heroes.Length == 1 && SidMenuStage.I.heroes[0].castId == "hero_explorer", "Alex is the only title preview hero");
                var alex = SidUI.RootRT.GetComponentsInChildren<Image>().FirstOrDefault(b => b.name == "Hero Alex");
                Check(!alex, "creator omits Alex's card");
                Check(!SidUI.RootRT.GetComponentsInChildren<Text>().Any(t => t.text.Contains("You'll arrive as Alex")), "creator omits Alex introduction");
                yield return Capture("creator-alex",1); CheckText("Alex creator");
                Check(SidMenuStage.I.Shown && SidMenuStage.I.Shown.castId == "hero_explorer" && SidMenuStage.I.Shown.gameObject.activeSelf, "creator previews Alex");
                Check(Resources.Load<Texture2D>("Portraits/hero_explorer"), "Alex portrait included");
                Screen.SetResolution(1024,768,false); yield return new WaitForSecondsRealtime(.5f);
                yield return Capture("creator-1024x768"); CheckText("small-window creator");
                Screen.SetResolution(1600,900,false); yield return new WaitForSecondsRealtime(.5f);
                var begin=SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.GetComponentsInChildren<Text>().Any(t=>t.text=="Begin your new life"));
                Check(begin,"creator has start button"); if (begin) begin.onClick.Invoke();
                if (Environment.GetCommandLineArgs().Contains("-sidneyCreatorOnly"))
                {
                    yield return new WaitForSecondsRealtime(5);
                    Check(game.Started && game.Mode == SidGame.GameMode.Play, "creator begins a playable new life");
                    results.Add("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
                    File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
                    Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
                    yield break;
                }
            }
            else game.NewGame("Polish verification", new SidLook());
            yield return new WaitForSecondsRealtime(5);
            SidSave.State.minutes = 14 * 60;
            var player = SidPlayer.I;
            player.Teleport(new Vector3(-8, 0.4f, 52), 0);
            yield return new WaitForSecondsRealtime(1);
            bool charactersOnly = imported || Environment.GetCommandLineArgs().Contains("-charactersOnly");
            if (imported)
            {
                Check(player.body.castId=="hero_explorer" && SidLooks.ModelId(SidSave.State.look)=="hero_explorer","new game starts as Alex");
                game.SaveNow(false); SidSave.State.look.modelId="";
                Check(SidSave.Load() && SidSave.State.look.modelId=="hero_explorer","Alex survives save and reload");
                SidWindows.Wardrobe(); yield return new WaitForSecondsRealtime(.8f);
                var wardrobeAlex=SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name=="Look hero_explorer");
                Check(SidWardrobe.IsOpen && wardrobeAlex,"wardrobe opens with Alex's tile");
                var other=SidCharacterCatalog.Wearable.FirstOrDefault(e=>e.id!="hero_explorer");
                if(other!=null)
                {
                    Check(SidWardrobe.TestTryOn(other.id) && player.body.castId==other.id,"wardrobe tries on "+other.id);
                    yield return Capture("wardrobe-try-on",1); CheckText("wardrobe");
                    SidWardrobe.TestCancel(); yield return null;
                    Check(player.body.castId=="hero_explorer" && SidLooks.ModelId(SidSave.State.look)=="hero_explorer","cancelling the wardrobe puts Alex back");
                }
                else { yield return Capture("wardrobe-alex"); CheckText("wardrobe"); SidWindows.CloseTop(); }
                var a=player.body.animator;
                Check(a.isHuman && a.avatar.isValid && a.runtimeAnimatorController,"Alex has valid humanoid and shared controller");
                CameraAt(player.transform.position + Vector3.forward*3.5f + Vector3.up*1.1f,player.transform.position+Vector3.up*.8f,38);
                yield return Capture("alex-standing",1);
                CheckGroundPose(player,"standing");
                var speed=typeof(SidPlayer).GetField("speedNow",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
                foreach(float pace in new[]{2.3f,5.2f})
                {
                    var start=player.transform.position; var leg=a.GetBoneTransform(HumanBodyBones.LeftUpperLeg); var rotation=leg.localRotation;
                    float turn=0,until=Time.realtimeSinceStartup+1.3f;
                    while(Time.realtimeSinceStartup<until) { speed.SetValue(player,pace); turn=Mathf.Max(turn,Quaternion.Angle(rotation,leg.localRotation)); yield return null; }
                    Check(Vector3.Distance(start,player.transform.position)>.5f && turn>5,"scripted "+(pace<3?"walking":"running")+" moves controller and animates legs");
                    CameraAt(player.transform.position+Vector3.forward*3.5f+Vector3.up*1.1f,player.transform.position+Vector3.up*.8f,38);
                    yield return Capture(pace<3?"alex-walking":"alex-running",.01f);
                }
                speed.SetValue(player,0f); yield return new WaitForSecondsRealtime(.5f);
                float floor=player.transform.position.y; player.TestJump(); yield return new WaitForSecondsRealtime(.2f);
                Check(player.transform.position.y>floor+.15f,"jump lifts Alex off the ground"); yield return Capture("alex-jump",.01f);
                yield return new WaitForSecondsRealtime(1);
                Check(player.GetComponent<CharacterController>().isGrounded,"jump lands on the ground");
                player.Teleport(new Vector3(-8,.4f,52),0); yield return new WaitForSecondsRealtime(.6f);
            }
            if (!charactersOnly)
            {
            foreach (var layout in new[] { (w: 1600, h: 900, scale: 1f), (w: 1280, h: 720, scale: 1.4f), (w: 1024, h: 768, scale: 1.4f) })
            {
                Screen.SetResolution(layout.w, layout.h, false);
                SidSave.Settings.textScale = layout.scale; SidGame.ApplySettings();
                yield return new WaitForSecondsRealtime(0.6f);
                SidPhone.Open("map");
                yield return new WaitForSecondsRealtime(0.8f);
                string label = "map-" + layout.w + "x" + layout.h + "-text" + layout.scale.ToString("0.0");
                CheckText(label);
                var map = FindAnyObjectByType<SidMapView>();
                Check(map, "map interaction component exists");
                if (map)
                {
                    Check(Mathf.Approximately(map.Zoom, 1), "map opens at whole-town zoom");
                    var e = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, map.transform.position), scrollDelta = new Vector2(0, 2) };
                    ExecuteEvents.Execute(map.gameObject, e, ExecuteEvents.scrollHandler);
                    Check(map.Zoom > 1, "mouse-wheel event zooms map");
                    map.ZoomBy(100); Check(Mathf.Approximately(map.Zoom, 5), "maximum map zoom bounded");
                    e.button = PointerEventData.InputButton.Left;
                    ExecuteEvents.Execute(map.gameObject, e, ExecuteEvents.beginDragHandler);
                    e.position += new Vector2(10000, 10000);
                    ExecuteEvents.Execute(map.gameObject, e, ExecuteEvents.dragHandler);
                    var atlas = (RectTransform)map.transform.Find("Atlas");
                    var limit = Vector2.Max(Vector2.zero, (atlas.sizeDelta - ((RectTransform)map.transform).rect.size) * 0.5f);
                    Check(Mathf.Abs(atlas.anchoredPosition.x) <= limit.x + 1 && Mathf.Abs(atlas.anchoredPosition.y) <= limit.y + 1, "drag panning stays inside map bounds");
                    map.ZoomBy(0.001f); Check(Mathf.Approximately(map.Zoom, 1), "minimum map zoom bounded");
                    map.Focus(player.transform.position); Check(map.Zoom >= 2.2f, "Find me zooms to player");
                    yield return Capture(label + "-zoom");
                    map.ResetView();
                }
                yield return Capture(label);
                SidPhone.Close(); yield return null;
            }
            Screen.SetResolution(1600, 900, false); SidSave.Settings.textScale = 1; SidGame.ApplySettings();
            yield return new WaitForSecondsRealtime(0.5f);
            SidPhone.Open("actions"); yield return Capture("actions"); CheckText("actions"); SidPhone.Close();
            yield return null;
            SidMenu.ShowPause();
            var controls = SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b => b.GetComponentInChildren<Text>() && b.GetComponentInChildren<Text>().text == "Controls");
            Check(controls, "pause has controls help");
            if (controls)
            {
                controls.onClick.Invoke(); yield return Capture("controls-popup"); CheckText("controls popup");
                SidWindows.CloseTop(); yield return null;
                Check(game.Mode == SidGame.GameMode.Paused, "closing controls returns to pause");
            }
            SidMenu.HidePause();
            Check(Mathf.Approximately(Time.timeScale, 1), "resume restores game time");
            yield return null;
            }

            var body = player.body;
            var animator = body.animator;
            var blink = body.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(r => r.sharedMesh && r.sharedMesh.GetBlendShapeIndex("SidneyBlink") >= 0);
            if (imported)
            {
                // The Meshy export has a textured face and no eyelid morphs.
                // Verify the actual supplied appearance instead of requiring invented eyes.
                var skins = body.GetComponentsInChildren<SkinnedMeshRenderer>();
                Check(skins.Length == 1, "Meshy hero has one original mesh and no replacement eye inserts");
                var material = skins.FirstOrDefault()?.sharedMaterial;
                Check(material && material.shader.name == "Standard" && material.color == Color.white,
                    "Meshy material uses PBR shading without a color tint");
                Check(material && material.mainTexture && material.mainTexture.width == 2048
                    && material.GetTexture("_BumpMap") && material.GetTexture("_MetallicGlossMap"),
                    "original 2048 color texture, normal and packed surface maps are assigned");
            }
            else Check(blink, "hero has authored eyelid blendshape");
            if (blink)
            {
                int index = blink.sharedMesh.GetBlendShapeIndex("SidneyBlink");
                float maximum = 0, until = Time.realtimeSinceStartup + 6;
                while (Time.realtimeSinceStartup < until) { maximum = Mathf.Max(maximum, blink.GetBlendShapeWeight(index)); yield return null; }
                Check(maximum > 60, "automatic blink closes eyes during idle");
                var head = animator.GetBoneTransform(HumanBodyBones.Head).position;
                CameraAt(head + player.transform.forward * 1.8f + Vector3.up * 0.1f, head, 34);
                void SetEyes(float value)
                {
                    foreach(var r in body.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        int shape=r.sharedMesh ? r.sharedMesh.GetBlendShapeIndex("SidneyBlink") : -1;
                        if(shape>=0) r.SetBlendShapeWeight(shape,value);
                    }
                }
                body.enabled = false; SetEyes(0); yield return Capture("eyes-open");
                SetEyes(100); yield return Capture("eyes-closed");
                SetEyes(0); body.enabled = true;
            }
            var chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            var before = chest.localRotation; yield return new WaitForSecondsRealtime(0.7f);
            Check(Quaternion.Angle(before, chest.localRotation) > 0.05f, "idle pose has visible breathing motion");
            // the emotes update: 1 wave, 2 hand held out for a handshake, 3-5 the three dances
            for (int slot = 1; slot <= SidControls.EmoteNames.Length; slot++)
            {
                player.PlayEmote(slot); yield return new WaitForSecondsRealtime(0.55f);
                bool playing = slot == 1 ? animator.GetCurrentAnimatorStateInfo(0).IsTag("Gesture")
                    : slot == 2 ? body.Offering && animator.GetCurrentAnimatorStateInfo(0).IsName("HandOffer")
                    : body.Dancing && body.DanceStyle == slot - 2 && animator.GetCurrentAnimatorStateInfo(0).IsName(slot == 3 ? "Dance" : "Dance" + (slot - 2));
                Check(playing, "emote slot " + slot + " (" + SidControls.EmoteNames[slot - 1] + ") enters animation");
                CameraAt(player.transform.position + player.transform.forward * 3.2f + player.transform.right * 1.7f + Vector3.up * 1.3f, player.transform.position + Vector3.up * 0.9f, 42);
                yield return Capture("emote-" + slot, slot >= 3 ? 0.8f : 0.1f);
                if (slot == 2)
                {
                    var hand = animator.GetBoneTransform(HumanBodyBones.RightHand).position - player.transform.position;
                    results.Add("OFFER hand forward=" + Vector3.Dot(hand, player.transform.forward).ToString("F3") + " up=" + hand.y.ToString("F3"));
                    // retargeted poses scale with each avatar, so measure against its size
                    Check(Vector3.Dot(hand, player.transform.forward) > 0.25f * animator.humanScale, "the handshake holds the hand out in front");
                }
                body.CancelAction(); yield return new WaitForSecondsRealtime(0.4f);
            }
            Check(animator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"), "cancel action returns to idle");
            bool seated = player.SitOnGround();
            Check(seated && player.GroundSitting && !player.GetComponent<CharacterController>().enabled, "ground sit enters seated state");
            CameraAt(player.transform.position + player.transform.forward * 2.8f + player.transform.right * 1.6f + Vector3.up * 1.1f, player.transform.position + Vector3.up * 0.45f, 44);
            yield return Capture("ground-sitting", 3);
            CheckGroundPose(player);
            player.Stand(); yield return new WaitForSecondsRealtime(0.5f);
            Check(!player.IsSeated && player.GetComponent<CharacterController>().enabled, "stand restores walking controller");
            var bench = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Seat && i.seat && !i.occupied);
            if (bench) { player.SitOn(bench); yield return new WaitForSecondsRealtime(0.6f); Check(player.SeatedOn == bench, "bench seating still works"); player.Stand(); Check(!bench.occupied, "standing frees bench"); }

            if (charactersOnly)
            {
                Check(errors == 0, "runtime has no errors (" + errors + ")");
                results.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
                File.WriteAllLines(Path.Combine(folder, "character-checks.txt"), results);
                Application.Quit(failures == 0 ? 0 : 1); yield break;
            }

            foreach (var id in new[] { "books", "cafe", "supplies", "market", "flowers" })
            {
                var p = SidWorld.I.Poi("shop", id); var door = p.V3("door"); var inside = p.V3("inside");
                var front = Quaternion.Euler(0, p.F("yaw") + 180, 0) * Vector3.forward;
                player.Teleport(door + front * 2 + Vector3.up * 0.1f, p.F("yaw"));
                var mid = new Vector3(inside.x, door.y + 2.3f, inside.z) + front * 8.2f;
                CameraAt(mid + front * 11 + Vector3.up * 0.4f, mid, 53);
                SidSave.State.minutes = 14 * 60;
                yield return Capture("shop-" + id);
                var entry = SidInteractable.All.FirstOrDefault(i => i && i.kind == SidKind.Door && i.interior && i.target && Vector3.Distance(i.transform.position, door) < 3);
                Check(entry, id + " has functional entrance");
                if (entry)
                {
                    game.Interact(entry); yield return new WaitForSecondsRealtime(1.5f);
                    Check(player.InInterior && SidRoom.Current, id + " door reaches room");
                }
                if (id == "wardrobe")
                {
                    player.Teleport(door + front * 2 + Vector3.up * 0.1f, p.F("yaw"));
                    SidSave.State.minutes = 21.5f * 60; CameraAt(mid + front * 11 + Vector3.up * 0.4f, mid, 53);
                    yield return Capture("shop-wardrobe-night", 1);
                }
            }
            SidSave.State.minutes = 14 * 60;
            player.Teleport(new Vector3(-8, 0.3f, 42), 0);
            CameraAt(new Vector3(8, 3.4f, 44), new Vector3(-4, 3.5f, 30), 55); yield return Capture("bandshell-front");
            CameraAt(new Vector3(-10, 3.3f, 20), new Vector3(-4, 3.6f, 30), 60); yield return Capture("bandshell-rear");
            CameraAt(new Vector3(12, 3.5f, 23), new Vector3(-4, 3.5f, 30), 58); yield return Capture("bandshell-side");
            Check(errors == 0, "runtime has no errors (" + errors + ")");
            results.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), results);
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit(failures == 0 ? 0 : 1);
        }

        void CheckGroundPose(SidPlayer player, string pose="ground seated")
        {
            var a = player.body.animator;
            float floor = player.transform.position.y;
            if (Physics.Raycast(player.transform.position + Vector3.up * 0.3f, Vector3.down, out var hit, 2, ~((1 << 2) | (1 << 4) | (1 << 8)), QueryTriggerInteraction.Ignore))
            {
                floor = hit.point.y;
                results.Add("GROUND collider=" + hit.collider.name + " floor=" + floor.ToString("F3"));
            }
            results.Add("GROUND root=" + player.transform.position.ToString("F3") + " body=" + player.body.transform.position.ToString("F3") + " humanScale=" + a.humanScale.ToString("F3"));
            foreach (var bone in new[] { HumanBodyBones.Hips, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftHand, HumanBodyBones.RightHand })
            {
                var t = a.GetBoneTransform(bone);
                if (t) results.Add("GROUND " + bone + " height=" + (t.position.y - floor).ToString("F3") + " world=" + t.position.ToString("F3"));
            }
            float bottom = float.PositiveInfinity;
            foreach (var r in player.body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!r.enabled) continue;
                var mesh = new Mesh(); r.BakeMesh(mesh);
                foreach (var p in mesh.vertices) bottom = Mathf.Min(bottom, r.transform.TransformPoint(p).y);
                Destroy(mesh);
            }
            results.Add("GROUND baked skin bottom=" + bottom.ToString("F3") + " clearance=" + (bottom - floor).ToString("F3"));
            Check(bottom - floor < 0.065f && bottom - floor > -0.10f, pose + " skin rests on floor");
        }
    }
}
