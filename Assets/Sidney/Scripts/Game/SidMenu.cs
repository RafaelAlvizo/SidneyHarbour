using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Painted title screen, settings and the pause menu.  The game is online
    /// only: Single Player opens a private town of your own and Play Together its screen (SidPlayTogetherScreen), and a
    /// new character is made on arriving in a town.  The title's buttons, Settings (SidSettingsScreen) and the pause menu
    /// (SidPauseScreen) are UI Toolkit; the sign-in card and friends card are uGUI.</summary>
    public class SidMenu : MonoBehaviour
    {
        static SidMenu I;
        GameObject main, pause, settings;
        GameObject titleBackdrop;
        static bool gateClosed;             // the sign-in card was closed (cross, Esc or Log In); Log In opens it again
        string builtFor;                    // the account state the title's panel was built for (see RefreshMain)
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
            if (I.pause)
            {
                // a dialog of the pause menu goes back to its Paused card; on the card, Esc resumes
                if (SidPauseScreen.Current && SidPauseScreen.Current.gameObject == I.pause && SidPauseScreen.Current.Back()) return true;
                HidePause(); return true;
            }
            if (I.main && I.main.activeInHierarchy && GateShown)
            {
                if (SidRegisterScreen.Current)
                {
                    // UI Toolkit and the legacy input loop both see Esc. Never dismiss a draft
                    // or an in-flight registration when closing the country picker.
                    SidRegisterScreen.Current.CloseOverlay();
                    return true;
                }
                SetGate(false); return true;
            }
            return false;
        }

        public static void ShowMain()
        {
            Ensure(); HideAll();
            gateClosed = false;
            SidGame.I.SetMode(SidGame.GameMode.Menu);
            if (SidHUD.I) SidHUD.I.ClearToasts();                // nothing from the town follows the player to the title
            var backdrop = SidUI.New("Painted title backdrop", SidUI.RootRT).Fill();
            backdrop.SetAsFirstSibling();
            I.titleBackdrop = backdrop.gameObject;
            var picture = SidUI.New("Harbour", backdrop).gameObject.AddComponent<RawImage>();
            picture.texture = Resources.Load<Texture2D>(SidTitleScreen.BackgroundArt);
            picture.raycastTarget = false;
            picture.rectTransform.Fill();
            if (picture.texture)
            {
                var crop = picture.gameObject.AddComponent<AspectRatioFitter>();
                crop.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                crop.aspectRatio = (float)picture.texture.width / picture.texture.height;
            }
            I.titleBackdrop.SetActive(false);
            BuildMain(true);
        }

        /// <summary>Player accounts: rebuild the title's buttons (or its sign-in card) when the account changes, keeping
        /// the painted backdrop.  Only when something the panel shows changed, unless <paramref name="force"/>d (switching
        /// between the sign-in forms), so a half-typed form isn't wiped.</summary>
        public static void RefreshMain(bool force = false)
        {
            if (!I || !I.main) return;
            if (!force && (I.builtFor == AccountKey() || (GateShown && SidRegisterScreen.Wanted && SidRegisterScreen.Current))) return;
            I.main.SetActive(false); Destroy(I.main); I.main = null;
            BuildMain();
            if (SidGame.I) SyncMode(SidGame.I.Mode);
        }
        // the text size setting is in the key too: the title's labels are sized when it is built
        static string AccountKey() => SidAccount.Current + "|" + SidAccount.Offline + "|" + SidAccount.Nametag + "|" + SidAccountUI.GateTab + "|" + (SidAccount.CanPlay && SidSave.HasSave) + "|" + SidUI.Scale + "|" + GateShown;

        /// <summary>Show or hide the sign-in card (the title's Log In button, its cross, Esc).</summary>
        static void SetGate(bool open)
        {
            if (gateClosed == !open || (!open && SidRegisterScreen.Current && SidRegisterScreen.Current.Busy)) return;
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
        public static void PlaySinglePlayer()
        {
            if (SidTownLoading.Visible || !SidAccount.CanPlay || !SidGame.I || SidGame.I.Starting) return;
            var loading = SidTownLoading.Show();
            loading.Begin(SidOnline.PlayPrivate);
        }
        /// <summary>Play Together (SH-044): the open towns to visit and Open Your Town, after its "How Play Together Works" page
        /// unless the player chose Never Show Again.</summary>
        public static void PlayMultiplayer() => SidOnline.ShowPlayFromTitle();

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
            else if (GateShown && SidRegisterScreen.Wanted)
            {
                // Sign Up: the registration screen (UI Toolkit); Back and Sign In both lead to the login screen
                SidRegisterScreen.Create(r, new SidRegisterScreen.Actions { back = () => SidAccountUI.ShowSignIn(null), signIn = SidAccountUI.ShowSignIn });
            }
            else if (GateShown)
            {
                var shade = SidUI.Panel(r, new Color(0.1f, 0.12f, 0.2f, 0.38f), null, "Sign-in shade"); shade.sprite = null;
                ((RectTransform)shade.transform).Fill();
                SidAccountUI.Gate(r);
            }
            if (profile) SidAccountUI.AskLegacy();
        }

        public static void HideAll()
        {
            if (!I) return;
            if (I.pause) { Time.timeScale = 1; SidPauseBlur.End(); }
            foreach (var g in new[] { I.main, I.pause, I.settings, I.titleBackdrop })
                if (g) { g.SetActive(false); Destroy(g); }
            I.main = I.pause = I.settings = I.titleBackdrop = null;
        }

        internal static void SyncMode(SidGame.GameMode mode)
        {
            if (!I) return;
            if (mode != SidGame.GameMode.Menu && mode != SidGame.GameMode.Paused && mode != SidGame.GameMode.Window)
            { HideAll(); return; }
            bool menu = mode == SidGame.GameMode.Menu, paused = mode == SidGame.GameMode.Paused;
            if (I.main) I.main.SetActive(menu && !I.settings);
            if (I.titleBackdrop) I.titleBackdrop.SetActive(I.main && !I.main.activeSelf);
            if (I.pause) I.pause.SetActive(paused && !I.settings);
            if (I.settings) I.settings.SetActive(menu || paused);
        }

        // ------------------------------------------------------------ pause
        /// <summary>Esc in town: the pause menu (SidPauseScreen, the approved Figma design): Resume, Unstuck me (with its "Go back to your
        /// house?" dialog), Settings and Exit Game (with its "Leave Sidney Harbour?" dialog: Back to Title or close the game).  In the
        /// tutorial it also offers Skip this step and Leave the tutorial.  The town behind it is blurred (SidPauseBlur).</summary>
        public static void ShowPause()
        {
            Ensure();
            if (!SidGame.I || !SidGame.I.Started || SidGame.I.Mode != SidGame.GameMode.Play || I.pause) return;
            SidGame.I.SetMode(SidGame.GameMode.Paused);
            // Online this is a local input/menu state: physics, avatars and the host's simulation must keep running.
            Time.timeScale = SidOnline.InSession ? 1 : 0;
            bool tutorial = SidTutorial.Active;
            bool house = SidHousing.I && SidHousing.I.Active != null, cottage = !house && SidWorld.I && SidWorld.I.HasCottage;
            const string stuck = " Use this if you're stuck. Your progress isn't affected.";
            var content = new SidPauseScreen.Content
            {
                tutorial = tutorial,
                subtitle = () => tutorial ? "Mayor’s tour" : SidSave.State.DayName + " · " + SidSave.State.Clock,
                unstuckWhere = tutorial ? "Start of this step" : house ? "Back to my house" : cottage ? "Back to my cottage" : "Back to Bevan Avenue",
                goHomeTitle = tutorial ? "Start this step again?" : house ? "Go back to your house?" : cottage ? "Go back to your cottage?" : "Go back to Bevan Avenue?",
                goHomeBody = (tutorial ? "You'll go back to where this step began." : house || cottage ? "You'll appear at your front door." : "You'll appear on Bevan Avenue.") + stuck,
                goHomeButton = tutorial ? "Go back" : house || cottage ? "Go home" : "Go there",
            };
            var screen = SidPauseScreen.Create(SidUI.RootRT, content, new SidPauseScreen.Actions
            {
                resume = HidePause,
                unstuck = () => { HidePause(); SidGame.I.ResetToHome(); },
                settings = () => ShowSettings(() => { }),
                backToTitle = () => { HidePause(); SidGame.I.QuitToMenu(); },
                exitGame = ExitFromPause,
                skipStep = () => { HidePause(); SidTutorial.Restart(); },
                leaveTutorial = () => { HidePause(); SidTutorial.Leave(); },
            });
            I.pause = screen.gameObject;
            SidPauseBlur.Begin();
        }
        public static void HidePause()
        {
            Time.timeScale = 1;
            SidPauseBlur.End();
            if (I && I.pause) { I.pause.SetActive(false); Destroy(I.pause); I.pause = null; }
            if (I && I.settings) CloseSettings();
            SidGame.I.SetMode(SidGame.GameMode.Play);
        }

        /// <summary>Audits: stands in for closing the game (Exit Game in "Leave Sidney Harbour?").</summary>
        internal static Action QuitOverride;
        /// <summary>"Leave Sidney Harbour?" ▸ Exit Game: save where you are, then close the game (online, SidOnline leaves the session first).</summary>
        static void ExitFromPause()
        {
            if (SidGame.I && SidGame.I.Started) SidGame.I.SaveNow(false);
            if (QuitOverride != null) { QuitOverride(); return; }
            QuitGame();
        }

        // ------------------------------------------------------------ settings
        static void ShowSettings(Action back)
        {
            Ensure();
            if (I.settings) return;
            // the UI Toolkit Settings screen (SidSettingsScreen): over the painted harbour on the title, over a shaded town when paused
            var screen = SidSettingsScreen.Create(SidUI.RootRT, CloseSettings, SidGame.I && SidGame.I.Mode == SidGame.GameMode.Paused);
            I.settings = screen.gameObject;
            SyncMode(SidGame.I.Mode);
        }
        internal static void OpenSettingsForAudit() => ShowSettings(null);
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
                    if (!SidOnline.PersonalTown)
                    {
                        SidSettingsUI.Slider(content, "Voice chat", s.voice, v => { s.voice = v; SidVoiceSpeaker.ApplySettings(); }, 400, "mic", 56);
                        var voice = SidSettingsUI.Button(content, "Voice chat settings: microphone, push-to-talk, range", SidVoiceSettings.Open, 66);
                        voice.GetComponentInChildren<Text>().alignment = TextAnchor.MiddleLeft;
                        voice.GetComponentInChildren<Text>().rectTransform.offsetMin = new Vector2(78, 4);
                        voice.GetComponentInChildren<Text>().rectTransform.offsetMax = new Vector2(-60, -4);
                        SidSettingsUI.Icon(voice.targetGraphic.transform, "mic", SidSettingsUI.Ink).At(new Vector2(0, .5f), new Vector2(24, 0), new Vector2(36, 40));
                        SidSettingsUI.Icon(voice.targetGraphic.transform, "arrow", SidSettingsUI.Ink).At(new Vector2(1, .5f), new Vector2(-24, 0), new Vector2(24, 32));
                    }
                }
                else if (category == 1)
                {
                    var names = new[] { "Gentle", "Balanced", "Beautiful" };
                    SidSettingsUI.Choices(content, "Quality", names, () => s.quality, k => { s.quality = k; SidGame.ApplySettings(); SidHUD.I?.Toast("Graphics: " + names[k], SidUI.Sea, 2); });
                    SidSettingsUI.Choices(content, "Frame rate", new[] { "30 FPS", "60 FPS" }, () => s.fps == 30 ? 0 : 1,
                        k => { s.fps = k == 0 ? 30 : 60; SidGame.ApplySettings(); SidHUD.I?.Toast("Frame rate capped at " + s.fps + " FPS", SidUI.Sea, 2); });
                    SidSettingsUI.Toggle(content, "Full screen", s.fullscreen, SidGame.SetFullscreen, true);
                    SidSettingsUI.Slider(content, "Text size", (s.textScale - .8f) / .6f, v => s.textScale = .8f + v * .6f);
                    SidSettingsUI.Text(content, "Text size changes apply to newly opened windows.", 23, SidUI.Sea).rectTransform.Size(0, 44);
                }
                else if (category == 2)
                {
                    // the pov update: point and click, and exactly two camera views (SidPov.ViewMode): Follow and Town Overview
                    SidSettingsUI.Choices(content, "Camera view", SidPov.ViewNames, () => SidTownOverview.Active || SidTownOverview.Pending ? 1 : 0,
                        k => SidTownOverview.Choose(k == (int)SidPov.ViewMode.TownOverview));
                    SidSettingsUI.Slider(content, "Mouse speed", s.mouse / 2f, v => s.mouse = Mathf.Max(.2f, v * 2f), 330, null, 56);     // (turning the view: right-drag)
                    SidSettingsUI.Toggle(content, "Always jog (Shift to walk)", s.alwaysRun, v => s.alwaysRun = v, false, 56);
                    SidSettingsUI.Text(content, "Click where you want to go, and click people and things to use them. C switches between Follow and Town Overview as you play.", 23, SidUI.Sea).rectTransform.Size(0, 44);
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
