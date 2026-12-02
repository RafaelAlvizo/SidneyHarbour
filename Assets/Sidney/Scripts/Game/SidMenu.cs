using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Title screen over a slow cinematic tour of Sidney, settings and the pause menu.  The game is online
    /// only: Single Player opens a private town of your own and Multiplayer the Play together window (SidOnline), and a
    /// new character is made on arriving in a town.  The title's buttons are UI Toolkit (SidTitleScreen); the sign-in
    /// card, friends card, Settings and the pause menu are uGUI.</summary>
    public class SidMenu : MonoBehaviour
    {
        static SidMenu I;
        GameObject main, pause, settings;
        Coroutine tour;
        static bool gateClosed;             // the sign-in card was closed (cross, Esc or Log In); Log In opens it again
        string builtFor;                    // the account state the title's panel was built for (see RefreshMain)
        static readonly (Vector3 pos, Vector3 look, float hour)[] Tour = {
            (new Vector3(-150, 9, -13), new Vector3(-60, 3, 4), 11.0f),        // down Beacon Avenue under the bunting
            (new Vector3(55, 18, -55), new Vector3(-15, 2, 25), 13.5f),        // the harbour, wharf and park from the water
            (new Vector3(-118, 3, -70), new Vector3(-100, 2, -96), 10.0f),     // cottages on Bevan Avenue
            (new Vector3(-150, 22, 30), new Vector3(-120, 0, 55), 15.0f),      // a pocket garden behind the shops
            (new Vector3(-20, 7, 166), new Vector3(-47, 3, 141), 17.6f),       // Grace's House from the harbour promenade, late afternoon
            (new Vector3(-60, 3.5f, -10), new Vector3(-26, 3, 0), 19.4f) };    // golden hour at the roundabout

        static void Ensure() { if (!I) I = new GameObject("Menus").AddComponent<SidMenu>(); }
        void Awake() { SidAccount.Changed += AccountChanged; }
        void OnDestroy() { SidAccount.Changed -= AccountChanged; }
        static void AccountChanged() { if (SidAccount.CanPlay) gateClosed = false; RefreshMain(); }
        /// <summary>The login screen / sign-in card is up: nobody can play before signing in, so it opens with the title until it is closed.</summary>
        static bool GateShown => !SidAccount.CanPlay && !gateClosed;
        /// <summary>Shown on the title screen.</summary>
        public const string Version = "Update 2.0";

        /// <summary>The pause menu is open (its settings too).  Online the others see it: a paused player doesn't hold up the night.</summary>
        public static bool PauseOpen => I && I.pause;

        /// <summary>Esc on the title or pause screens (SidWindows.Escape): back out of the topmost menu surface.</summary>
        public static bool Back()
        {
            if (!I) return false;
            if (I.settings) { CloseSettings(); return true; }
            if (I.pause) { HidePause(); return true; }
            if (I.main && I.main.activeInHierarchy && GateShown) { SetGate(false); return true; }
            return false;
        }

        public static void ShowMain()
        {
            Ensure(); HideAll();
            gateClosed = false;
            SidGame.I.SetMode(SidGame.GameMode.Menu);
            if (SidHUD.I) SidHUD.I.ClearToasts();                // nothing from the town follows the player to the title
            if (SidAudio.I) SidAudio.I.forcedTrack = "music_title";
            var stage = SidMenuStage.I;
            if (stage) { stage.ShowTitle(SidSave.Settings.modelId); I.tour = I.StartCoroutine(I.TitleScene()); }
            else I.tour = I.StartCoroutine(I.CameraTour());
            BuildMain(true);
        }

        /// <summary>Player accounts: rebuild the title's buttons (or its sign-in card) when the account changes, keeping
        /// the camera tour.  Only when something the panel shows changed, unless <paramref name="force"/>d (switching
        /// between the sign-in forms), so a half-typed form isn't wiped.</summary>
        public static void RefreshMain(bool force = false)
        {
            if (!I || !I.main) return;
            if (!force && I.builtFor == AccountKey()) return;
            I.main.SetActive(false); Destroy(I.main); I.main = null;
            BuildMain();
            if (SidGame.I) SyncMode(SidGame.I.Mode);
        }
        // the text size setting is in the key too: the title's labels are sized when it is built
        static string AccountKey() => SidAccount.Current + "|" + SidAccount.Offline + "|" + SidAccount.Nametag + "|" + SidAccountUI.GateTab + "|" + (SidAccount.AgeBlock != null) + "|" + (SidAccount.CanPlay && SidSave.HasSave) + "|" + SidUI.Scale + "|" + GateShown;

        /// <summary>Show or hide the sign-in card (the title's Log In button, its cross, Esc).</summary>
        static void SetGate(bool open)
        {
            if (gateClosed == !open) return;
            gateClosed = !open;
            RefreshMain(true);
        }
        internal static void CloseGate() => SetGate(false);

        /// <summary>The top-left button: Log In opens (or closes) the sign-in card; once signed in it is the player's
        /// nametag and opens the profile.</summary>
        static void AccountButton()
        {
            if (SidAccount.CanPlay && !SidAccount.Automated) SidAccountUI.OpenProfile();
            else SetGate(gateClosed);
        }

        /// <summary>Exit: closes the game (in the editor, stops Play Mode).</summary>
        public static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        /// <summary>Single Player: a private town of your own, which only people with its code can join.  (The game is
        /// online only, so there is no offline solo mode; a brand-new player is first offered the tutorial.)</summary>
        public static void PlaySinglePlayer() => SidTutorial.BeforePlay(SidOnline.PlayPrivate);
        /// <summary>Multiplayer: the Play together window, with public towns, private codes and same-network towns.</summary>
        public static void PlayMultiplayer() => SidTutorial.BeforePlay(SidOnline.ShowPlay);

        /// <summary>The title: the UI Toolkit buttons and lettering (SidTitleScreen), with the login screen (SidLoginScreen) or the uGUI account card over it.  The design is a 1920x1080 frame; the panel scales with the window.</summary>
        static void BuildMain(bool intro = false)
        {
            I.builtFor = AccountKey();
            var r = SidUI.New("Main menu", SidUI.RootRT); r.Fill(); I.main = r.gameObject;
            bool profile = SidAccount.CanPlay && !SidAccount.Automated;
            SidTitleScreen.Create(r, new SidTitleScreen.Actions
            {
                singlePlayer = PlaySinglePlayer, multiplayer = PlayMultiplayer, settings = () => ShowSettings(null),
                quit = QuitGame, tutorial = SidTutorial.StartFromTitle, account = AccountButton
            }, intro);
            // nobody plays without an account: until the gate is closed the login screen (UI Toolkit, full screen, with Back to the
            // title) is shown; the other account forms (Create account, Forgot password, nametag...) are the uGUI card over a shade
            if (GateShown && SidLoginScreen.Wanted)
            {
                SidLoginScreen.Create(r, new SidLoginScreen.Actions { back = CloseGate, signUp = SidAccountUI.ShowRegister, forgot = SidAccountUI.ShowForgot });
            }
            else if (GateShown)
            {
                var shade = SidUI.Panel(r, new Color(0.1f, 0.12f, 0.2f, 0.38f), null, "Sign-in shade"); shade.sprite = null;
                ((RectTransform)shade.transform).Fill();
                SidAccountUI.Gate(r);
            }
            if (profile) SidAccountUI.AskLegacy();
        }

        IEnumerator TitleScene()
        {
            // late afternoon on the promenade: warm light, long shadows, the boats out on the water
            const float hour = 18.3f;
            SidSave.State.minutes = hour * 60;
            var stage = SidMenuStage.I;
            stage.TitleCameraIntro();
            float t = 0;
            while (true)
            {
                t += Time.unscaledDeltaTime;
                SidSave.State.minutes = hour * 60 + t * 0.05f;
                stage.TitleCamera(t);
                yield return null;
            }
        }

        IEnumerator CameraTour()
        {
            int i = 0;
            var cam = SidCamera.I;
            while (true)
            {
                var t = Tour[i % Tour.Length];
                SidSave.State.minutes = t.hour * 60;
                if (cam) { cam.transform.position = t.pos; cam.transform.LookAt(t.look); cam.Shot(t.pos, t.look, 48); }
                float time = 0;
                while (time < 11f)
                {
                    time += Time.unscaledDeltaTime;
                    if (cam) cam.Shot(t.pos + (t.look - t.pos).normalized * time * 0.6f + Vector3.up * time * 0.08f, t.look, 48);
                    SidSave.State.minutes = t.hour * 60 + time * 2;
                    yield return null;
                }
                i++;
            }
        }

        public static void HideAll()
        {
            if (!I) return;
            if (I.tour != null) I.StopCoroutine(I.tour);
            I.tour = null;
            if (I.pause) Time.timeScale = 1;
            foreach (var g in new[] { I.main, I.pause, I.settings })
                if (g) { g.SetActive(false); Destroy(g); }
            I.main = I.pause = I.settings = null;
        }

        internal static void SyncMode(SidGame.GameMode mode)
        {
            if (!I) return;
            if (mode != SidGame.GameMode.Menu && mode != SidGame.GameMode.Paused && mode != SidGame.GameMode.Window)
            { HideAll(); return; }
            bool menu = mode == SidGame.GameMode.Menu, paused = mode == SidGame.GameMode.Paused;
            if (I.main) I.main.SetActive(menu && !I.settings);
            if (I.pause) I.pause.SetActive(paused && !I.settings);
            if (I.settings) I.settings.SetActive(menu || paused);
        }

        // ------------------------------------------------------------ pause
        public static void ShowPause()
        {
            Ensure();
            if (!SidGame.I || !SidGame.I.Started || SidGame.I.Mode != SidGame.GameMode.Play || I.pause) return;
            SidGame.I.SetMode(SidGame.GameMode.Paused);
            // Online this is a local input/menu state: physics, avatars and the host's simulation must keep running.
            Time.timeScale = SidOnline.InSession ? 1 : 0;
            bool profile = SidAccount.SignedIn && !SidAccount.Automated;
            bool tutorial = SidTutorial.Active;
            // one button more either way: the tutorial adds its own two (skip a step, leave) and has no photo mode; everywhere
            // else the menu offers the tutorial
            const float extra = 78;
            var body = SidUI.Modal("Paused", out var root, 640, (profile ? 890 : 888) + extra, tutorial ? "Tutorial · practice meadow" : SidSave.State.DayName + " · " + SidSave.State.Clock);
            I.pause = root;
            var col = SidUI.VStack(body, 14); col.Fill();
            SidUI.Button(col, "Resume", HidePause, SidUI.Style.Primary, 28, 0, 70);
            if (tutorial)
            {
                SidUI.Button(col, "Skip this step", () => { HidePause(); SidTutorial.SkipStep(); }, SidUI.Style.Secondary, 26, 0, 64);
                SidUI.Button(col, "Leave the tutorial", () => { HidePause(); SidTutorial.Leave(); }, SidUI.Style.Secondary, 26, 0, 64);
            }
            SidUI.Button(col, "Save game", () => { SidGame.I.SaveNow(true); }, SidUI.Style.Secondary, 26, 0, 64);
            if (!tutorial) SidUI.Button(col, "Photo mode · K", () => { HidePause(); SidPhotoMode.Enter(); }, SidUI.Style.Secondary, 26, 0, 64);
            string home = SidHousing.I && SidHousing.I.Active != null ? "my house" : SidWorld.I && SidWorld.I.HasCottage ? "my cottage" : "Bevan Avenue";
            SidUI.Button(col, tutorial ? "Unstuck me · back to the start of this step" : "Unstuck me · back to " + home, () => { HidePause(); SidGame.I.ResetToHome(); }, SidUI.Style.Secondary, 24, 0, 64);
            if (profile) SidUI.Button(col, "My profile · " + SidAccount.Nametag, SidAccountUI.OpenProfile, SidUI.Style.Secondary, 26, 0, 64);
            if (profile || SidOnline.InSession) SidUI.Button(col, "People & friends · P", () => SidPeople.Open(), SidUI.Style.Secondary, 26, 0, 64);
            SidUI.Button(col, "Settings", () => ShowSettings(() => { }), SidUI.Style.Secondary, 26, 0, 64);
            // the weather is the Harbour Office's to choose; only automated tours and audits still pick it here
            if (SidAccount.Automated) SidUI.Button(col, "Weather", SidWindows.Weather, SidUI.Style.Secondary, 26, 0, 64);
            SidUI.Button(col, "Controls", SidWindows.Controls, SidUI.Style.Secondary, 26, 0, 64);
            if (!tutorial) SidUI.Button(col, "Play tutorial", SidTutorial.FromPause, SidUI.Style.Secondary, 26, 0, 64);
            SidUI.Button(col, "Back to title", () => { HidePause(); SidGame.I.QuitToMenu(); }, SidUI.Style.Ghost, 24, 0, 58);
        }
        public static void HidePause()
        {
            Time.timeScale = 1;
            if (I && I.pause) { I.pause.SetActive(false); Destroy(I.pause); I.pause = null; }
            if (I && I.settings) CloseSettings();
            SidGame.I.SetMode(SidGame.GameMode.Play);
        }

        // ------------------------------------------------------------ settings
        static void ShowSettings(Action back)
        {
            Ensure();
            if (I.settings) return;
            var body = SidSettingsUI.Window("Settings", "gear", out var root, new Vector2(1760, 680), CloseSettings);
            I.settings = root;
            SettingsPanel(body);
            SyncMode(SidGame.I.Mode);
        }
        /// <summary>The settings card's cross, and Esc over it (title or pause): keep the choices and close.</summary>
        static void CloseSettings()
        {
            SidSave.SaveSettings(); SidGame.ApplySettings();
            if (I && I.settings) { I.settings.SetActive(false); Destroy(I.settings); I.settings = null; }
            if (SidGame.I) SyncMode(SidGame.I.Mode);
            RefreshMain();                  // on the title, a new text size re-lays the title's labels
        }

        public static void SettingsPanel(RectTransform parent)
        {
            var s = SidSave.Settings;
            var design = SidUI.New("Settings categories", parent);
            design.At(new Vector2(.5f, .5f), Vector2.zero, new Vector2(1640, 500));
            var fit = design.gameObject.AddComponent<SidScreenFit>(); fit.designSize = design.sizeDelta; fit.Refresh();
            var sidebar = SidUI.Panel(design, SidUI.Hex("#EEE8DD"), SidUI.RoundLg, "Categories");
            ((RectTransform)sidebar.transform).Place(Vector2.zero, new Vector2(0, 1), Vector2.zero, new Vector2(350, 0));
            var nav = SidUI.VStack(sidebar.transform, 12); nav.Fill(12);
            var panel = SidUI.Panel(design, SidSettingsUI.Paper, SidUI.RoundLg, "Selected category");
            ((RectTransform)panel.transform).Place(Vector2.zero, Vector2.one, new Vector2(376, 0), Vector2.zero);
            var content = SidUI.VStack(panel.transform, 10); content.Fill(16);
            var labels = new[] { "Audio", "Graphics", "Controls", "Comfort & accessibility" };
            var icons = new[] { "audio", "graphics", "controls", "comfort" };
            var tabs = new Button[4];
            void Select(int category)
            {
                SidUI.Clear(content);
                for (int i = 0; i < tabs.Length; i++)
                {
                    SidSettingsUI.Paint(tabs[i], i == category);
                    foreach (var icon in tabs[i].GetComponentsInChildren<SidSettingsIcon>()) icon.color = i == category ? Color.white : SidSettingsUI.Ink;
                }
                SidSettingsUI.Heading(content, labels[category], icons[category]);
                if (category == 0)
                {
                    // 56 keeps Music, the harbour-radio switch and the other audio rows inside the category panel
                    SidSettingsUI.Slider(content, "Music", s.music, v => { s.music = v; SidAudio.ApplySettings(); SidRadio.SettingsChanged(); }, 400, "music", 56);
                    SidSettingsUI.Toggle(content, "Harbour radio (town-wide music)", s.radioOn, v => { s.radioOn = v; SidRadio.SettingsChanged(); }, false, 48);
                    SidSettingsUI.Slider(content, "Effects", s.sfx, v => { s.sfx = v; SidAudio.ApplySettings(); }, 400, "effects", 56);
                    SidSettingsUI.Slider(content, "Ambience", s.ambience, v => { s.ambience = v; SidAudio.ApplySettings(); }, 400, "ambience", 56);
                    SidSettingsUI.Slider(content, "Voice chat", s.voice, v => { s.voice = v; SidVoiceSpeaker.ApplySettings(); }, 400, "mic", 56);
                    var voice = SidSettingsUI.Button(content, "Voice chat settings: microphone, push-to-talk, range", SidVoiceSettings.Open, 66);
                    voice.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                    voice.GetComponentInChildren<Text>().rectTransform.offsetMin = new Vector2(78, 4);
                    voice.GetComponentInChildren<Text>().rectTransform.offsetMax = new Vector2(-60, -4);
                    SidSettingsUI.Icon(voice.targetGraphic.transform, "mic", SidSettingsUI.Ink).At(new Vector2(0, .5f), new Vector2(24, 0), new Vector2(36, 40));
                    SidSettingsUI.Icon(voice.targetGraphic.transform, "arrow", SidSettingsUI.Ink).At(new Vector2(1, .5f), new Vector2(-24, 0), new Vector2(24, 32));
                }
                else if (category == 1)
                {
                    var names = new[] { "Gentle", "Balanced", "Beautiful" };
                    SidSettingsUI.Choices(content, "Quality", names, () => s.quality, k => { s.quality = k; SidGame.ApplySettings(); SidHUD.I?.Toast("Graphics: " + names[k], SidUI.Sea, 2); });
                    SidSettingsUI.Choices(content, "Frame rate", new[] { "30 FPS", "60 FPS" }, () => s.fps == 30 ? 0 : 1,
                        k => { s.fps = k == 0 ? 30 : 60; SidGame.ApplySettings(); SidHUD.I?.Toast("Frame rate capped at " + s.fps + " FPS", SidUI.Sea, 2); });
                    SidSettingsUI.Toggle(content, "Fullscreen", Screen.fullScreen, SidGame.SetFullscreen, true);
                    SidSettingsUI.Slider(content, "Text size", (s.textScale - .8f) / .6f, v => s.textScale = .8f + v * .6f);
                    SidSettingsUI.Text(content, "Text size changes apply to newly opened windows.", 23, SidUI.Sea).rectTransform.Size(0, 44);
                }
                else if (category == 2)
                {
                    // the pov update: point and click (the default), or the keyboard and mouse controls from before it.
                    // Each has its own few options, so the panel is laid out again when the choice changes.
                    bool point = SidPov.Click;
                    SidSettingsUI.Choices(content, "Movement", new[] { "Point and click", "Keyboard (classic)" }, () => SidPov.Click ? 0 : 1,
                        k => { if ((k == 0) != SidPov.Click) { SidPov.SetClick(k == 0); Select(2); } });
                    if (point)
                    {
                        SidSettingsUI.Choices(content, "Camera view", Array.ConvertAll(SidPov.Views, v => v.name), () => SidPov.ViewIndex, k => SidPov.SetView(k, false));
                        SidSettingsUI.Slider(content, "Mouse speed", s.mouse / 2f, v => s.mouse = Mathf.Max(.2f, v * 2f), 330, null, 56);     // (turning the view: right-drag)
                        SidSettingsUI.Toggle(content, "Always jog (Shift to walk)", s.alwaysRun, v => s.alwaysRun = v, false, 56);
                        SidSettingsUI.Text(content, "Click where you want to go, and click people and things to use them. C changes the camera view as you play.", 23, SidUI.Sea).rectTransform.Size(0, 44);
                    }
                    else
                    {
                        SidSettingsUI.Slider(content, "Mouse speed", s.mouse / 2f, v => s.mouse = Mathf.Max(.2f, v * 2f), 330, null, 56);
                        SidSettingsUI.Toggle(content, "Invert camera Y", s.invertY, v => s.invertY = v, false, 56);
                        SidSettingsUI.Toggle(content, "Always jog (Shift to walk)", s.alwaysRun, v => s.alwaysRun = v, false, 56);
                        SidSettingsUI.Toggle(content, "First-person view (C to switch)", s.firstPerson, v => { s.firstPerson = v; if (SidCamera.I) SidCamera.I.firstPerson = v; }, false, 56);
                    }
                }
                else
                {
                    SidSettingsUI.Choices(content, "Minimap", new[] { "Off", "Turns", "North up" }, () => !s.showMinimap ? 0 : s.minimapNorthUp ? 2 : 1,
                        k => { s.showMinimap = k > 0; s.minimapNorthUp = k == 2; }, 400);
                    Divider(content);
                    SidSettingsUI.Toggle(content, "Reduce motion", s.reduceMotion, v => s.reduceMotion = v, true, 90);
                    Divider(content);
                    SidSettingsUI.Toggle(content, "Subtitles for voices", s.subtitles, v => s.subtitles = v, true, 90);
                    Divider(content);
                }
            }
            for (int i = 0; i < tabs.Length; i++)
            {
                int category = i;
                tabs[i] = SidSettingsUI.Button(nav, labels[i], () => Select(category), i == 3 ? 120 : 86);
                var caption = tabs[i].GetComponentInChildren<Text>(); caption.alignment = TextAnchor.MiddleLeft;
                caption.rectTransform.offsetMin = new Vector2(94, 6); caption.rectTransform.offsetMax = new Vector2(-44, -6);
                SidSettingsUI.Icon(tabs[i].targetGraphic.transform, icons[i], SidSettingsUI.Ink).At(new Vector2(0, .5f), new Vector2(22, 0), new Vector2(48, 48));
                SidSettingsUI.Icon(tabs[i].targetGraphic.transform, "arrow", SidSettingsUI.Ink).At(new Vector2(1, .5f), new Vector2(-16, 0), new Vector2(20, 30));
            }
            Select(0);
        }

        static void Divider(Transform parent)
        {
            var line = SidUI.Panel(parent, SidUI.Hex("#EEE8DF"), null, "Divider"); line.sprite = null;
            ((RectTransform)line.transform).Size(0, 2);
        }
        internal static void Slider(Transform parent, string label, float value, Action<float> set)
        {
            var row = SidUI.HStack(parent, 14); row.Size(0, 52);
            var caption = SidUI.Label(row, label, 24, SidUI.Bold, SidUI.Ink).rectTransform.Size(0, 50).Flex(1);
            var captionLayout = caption.GetComponent<LayoutElement>(); captionLayout.minWidth = 0; captionLayout.preferredWidth = 0;
            var bg = SidUI.Panel(row, new Color(0, 0, 0, 0.1f), SidUI.Pill, "Track"); ((RectTransform)bg.transform).Size(0, 18).Flex(1);
            var sl = bg.gameObject.AddComponent<UnityEngine.UI.Slider>();
            var fillArea = SidUI.New("Fill Area", bg.transform); fillArea.Fill();
            var fill = SidUI.Panel(fillArea, SidUI.Sage, SidUI.Pill, "Fill"); ((RectTransform)fill.transform).Fill();
            var handleArea = SidUI.New("Handle Area", bg.transform); handleArea.Fill();
            var handle = SidUI.Panel(handleArea, Color.white, SidUI.Circle, "Handle"); ((RectTransform)handle.transform).sizeDelta = new Vector2(34, 34);
            var o = handle.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0, 0, 0, 0.2f);
            sl.fillRect = (RectTransform)fill.transform; sl.handleRect = (RectTransform)handle.transform; sl.targetGraphic = handle;
            sl.minValue = 0; sl.maxValue = 1; sl.value = Mathf.Clamp01(value);
            sl.onValueChanged.AddListener(v => set(v));
        }
        internal static void Toggle(Transform parent, string label, bool value, Action<bool> set)
        {
            var row = SidUI.HStack(parent, 14); row.Size(0, 52);
            var box = SidUI.Panel(row, value ? SidUI.Sage : new Color(0, 0, 0, 0.12f), SidUI.Pill, "Toggle"); ((RectTransform)box.transform).Size(76, 40);
            var knob = SidUI.Icon(box.transform, SidUI.Circle, Color.white, 32); var kr = (RectTransform)knob.transform;
            kr.anchorMin = kr.anchorMax = new Vector2(value ? 0.73f : 0.27f, 0.5f); kr.anchoredPosition = Vector2.zero;
            bool v = value;
            var btn = box.gameObject.AddComponent<Button>();
            btn.onClick.AddListener(() => { v = !v; set(v); box.color = v ? SidUI.Sage : new Color(0, 0, 0, 0.12f); kr.anchorMin = kr.anchorMax = new Vector2(v ? 0.73f : 0.27f, 0.5f); SidAudio.Click(); });
            SidUI.Label(row, label, 24, SidUI.Bold, SidUI.Ink).rectTransform.Size(0, 50).Flex(1);
        }
    }
}
