using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Title screen over a slow cinematic tour of Sidney, the character creator,
    /// settings and the pause menu.</summary>
    public class SidMenu : MonoBehaviour
    {
        static SidMenu I;
        GameObject main, creator, pause, settings;
        Coroutine tour;
        static readonly (Vector3 pos, Vector3 look, float hour)[] Tour = {
            (new Vector3(-150, 9, -13), new Vector3(-60, 3, 4), 11.0f),        // down Beacon Avenue under the bunting
            (new Vector3(55, 18, -55), new Vector3(-15, 2, 25), 13.5f),        // the harbour, wharf and park from the water
            (new Vector3(-118, 3, -70), new Vector3(-100, 2, -96), 10.0f),     // cottages on Bevan Avenue
            (new Vector3(-150, 22, 30), new Vector3(-120, 0, 55), 15.0f),      // a pocket garden behind the shops
            (new Vector3(20, 6, 140), new Vector3(60, 2, 185), 17.6f),         // marina in the late afternoon
            (new Vector3(-60, 3.5f, -10), new Vector3(-26, 3, 0), 19.4f) };    // golden hour at the roundabout

        static void Ensure() { if (!I) I = new GameObject("Menus").AddComponent<SidMenu>(); }
        /// <summary>Shown on the title screen.</summary>
        public const string Version = "Update 2.0";

        /// <summary>Esc on the title or pause screens (SidWindows.Escape): back out of the topmost menu surface.</summary>
        public static bool Back()
        {
            if (!I) return false;
            if (I.settings) { CloseSettings(); return true; }
            if (I.creator) { Destroy(I.creator); ShowMain(); return true; }
            if (I.pause) { HidePause(); return true; }
            return false;
        }

        public static void ShowMain()
        {
            Ensure(); HideAll();
            SidGame.I.SetMode(SidGame.GameMode.Menu);
            if (SidAudio.I) SidAudio.I.forcedTrack = "music_title";
            var stage = SidMenuStage.I;
            if (stage) { stage.ShowTitle(SidSave.Settings.modelId); I.tour = I.StartCoroutine(I.TitleScene()); }
            else I.tour = I.StartCoroutine(I.CameraTour());
            var r = SidUI.New("Main menu", SidUI.RootRT); r.Fill(); I.main = r.gameObject;
            // the clay logo, with a cream ribbon underneath
            var logoSprite = Resources.Load<Sprite>("UI/logo");
            if (logoSprite)
            {
                var logo = SidUI.Icon(r, logoSprite, Color.white, 600);
                ((RectTransform)logo.transform).At(new Vector2(0, 1), new Vector2(34, -6), new Vector2(660, 370));
            }
            else
            {
                var title = SidUI.Label(r, "Sidney Harbour", 100, SidUI.Heavy, SidUI.Hex("#3E7FA6"), TextAnchor.UpperLeft);
                ((RectTransform)title.transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(70, -220), new Vector2(900, -60));
            }
            var ribbon = SidUI.Panel(r, SidUI.Hex("#FBEFD9"), SidUI.Pill, "Ribbon", true);
            var rr = ((RectTransform)ribbon.transform).At(new Vector2(0, 1), new Vector2(78, -360), new Vector2(580, 58));
            var edge = ribbon.gameObject.AddComponent<Outline>(); edge.effectColor = SidUI.Hex("#B98A60"); edge.effectDistance = new Vector2(2, -2);
            var tag = SidUI.Label(rr, "a cozy life by the sea  ·  Sidney, British Columbia", 30, SidUI.Hand, SidUI.Hex("#8A5A3C"), TextAnchor.MiddleCenter);
            ((RectTransform)tag.transform).Fill(6);
            // buttons with little icons, like painted wooden signs
            var col = SidUI.VStack(r, 16, 0, TextAnchor.UpperLeft, true);
            col.At(new Vector2(0, 1), new Vector2(84, -448), new Vector2(520, 470));
            if (SidSave.HasSave) MenuButton(col, "Continue", "play", () => SidGame.I.Continue(), true);
            MenuButton(col, "New Life in Sidney", "home", () => ShowCreator(), !SidSave.HasSave);
            MenuButton(col, "Visit a Friend (Co-op)", "people", () => SidNet.ShowLobby(), false);
            MenuButton(col, "Settings", "gear", () => ShowSettings(null), false);
            MenuButton(col, "Quit", "door", Application.Quit, false);
            var ver = SidUI.Label(r, Version + " · Made in British Columbia with love", 18, SidUI.Bold, new Color(1, 1, 1, 0.9f), TextAnchor.LowerRight); ver.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.45f);
            ((RectTransform)ver.transform).Place(new Vector2(0.5f, 0), new Vector2(1, 0), new Vector2(0, 20), new Vector2(-30, 60));
        }

        static Button MenuButton(Transform parent, string label, string icon, Action onClick, bool primary)
        {
            var b = SidUI.Button(parent, "", onClick, primary ? SidUI.Style.Primary : SidUI.Style.Secondary, 30, 520, primary ? 80 : 72);
            var face = b.targetGraphic.transform;
            var sp = Resources.Load<Sprite>("UI/icon_" + icon);
            var ink = primary ? Color.white : SidUI.Hex("#6B4A3A");
            if (sp) { var ic = SidUI.Icon(face, sp, ink, 38); ((RectTransform)ic.transform).At(new Vector2(0, 0.5f), new Vector2(34, 0), new Vector2(38, 38)); }
            var t = SidUI.Label(face, label, primary ? 32 : 28, SidUI.Heavy, primary ? Color.white : SidUI.Ink, TextAnchor.MiddleLeft);
            ((RectTransform)t.transform).Place(Vector2.zero, Vector2.one, new Vector2(96, 0), new Vector2(-20, 0));
            if (primary)
            {
                // a little sprout on the right of the main button
                for (int k = 0; k < 2; k++)
                {
                    var leaf = SidUI.Icon(face, SidUI.Circle, SidUI.Hex(k == 0 ? "#BFE3A6" : "#9ED08A"), 22);
                    var lr = (RectTransform)leaf.transform; lr.At(new Vector2(1, 0.5f), new Vector2(-34 - k * 16, 6 - k * 10), new Vector2(26, 15)); lr.localRotation = Quaternion.Euler(0, 0, k == 0 ? 35 : -30);
                }
            }
            return b;
        }

        IEnumerator TitleScene()
        {
            SidSave.State.minutes = 17.3f * 60;
            var stage = SidMenuStage.I; var cam = SidCamera.I;
            if (cam && stage.titleCam) { cam.transform.position = stage.titleCam.position; cam.transform.LookAt(stage.titleLook.position); }
            float t = 0;
            while (true)
            {
                t += Time.unscaledDeltaTime;
                SidSave.State.minutes = 17.3f * 60 + t * 0.05f;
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
            foreach (var g in new[] { I.main, I.creator, I.pause, I.settings }) if (g) Destroy(g);
        }

        // ------------------------------------------------------------ character creator
        /// <summary>A new life: Alex (the starting hero of Update 2.0) and your name.  Other looks are found later in
        /// the wardrobe (your cottage dresser, Coastal Threads, the phone's Actions).</summary>
        public static void ShowCreator()
        {
            Ensure();
            var look = new SidLook { modelId = SidLooks.DefaultModel, hero = SidLooks.LegacyAlexIndex };
            if (I.main) I.main.SetActive(false);
            if (I.tour != null) I.StopCoroutine(I.tour);
            var stage = SidMenuStage.I;
            if (stage) { stage.ShowSelect(); stage.SelectCamera(); }
            SidSave.State.minutes = 16.5f * 60;
            var r = SidUI.New("Creator", SidUI.RootRT); r.Fill(); I.creator = r.gameObject;
            var card = SidUI.Panel(r, new Color(0.99f, 0.965f, 0.92f, 0.95f), SidUI.RoundLg, "Card", true);
            var cr = ((RectTransform)card.transform).At(new Vector2(0, 0.5f), new Vector2(36, 0), new Vector2(1000, 900));
            var fit = card.gameObject.AddComponent<SidScreenFit>(); fit.designSize = cr.sizeDelta; fit.Refresh();
            var t = SidUI.Label(cr, "Who's moving to Sidney?", 46, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft);
            float titleHeight = SidUI.TextHeight(t, 912);
            t.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(44, -32 - titleHeight), new Vector2(-44, -32));
            var sub = SidUI.Label(cr, "You'll arrive as Alex. Tell the town your name, then make yourself at home.", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft);
            float subtitleTop = 40 + titleHeight, subtitleHeight = SidUI.TextHeight(sub, 912);
            sub.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(44, -subtitleTop - subtitleHeight), new Vector2(-44, -subtitleTop));
            // Alex's card: portrait, name and a little about them
            var hero = SidLooks.Heroes[0];
            var alex = SidUI.Panel(cr, SidUI.Hex("#E3F0DC"), SidUI.RoundLg, "Hero " + hero.name);
            ((RectTransform)alex.transform).Place(Vector2.zero, Vector2.one, new Vector2(40, 330), new Vector2(-40, -subtitleTop - subtitleHeight - 22));
            // a round medallion: the square studio portrait clipped to a disc of its own backdrop colour, with a white rim
            var frame = SidUI.Panel(alex.transform, SidUI.Hex("#E9DFCB"), SidUI.Circle, "Frame");
            ((RectTransform)frame.transform).At(new Vector2(0, 0.5f), new Vector2(34, 0), new Vector2(220, 220));
            frame.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var portrait = SidUI.Portrait(hero.id);
            if (portrait) ((RectTransform)SidUI.Icon(frame.transform, portrait, Color.white, 220).transform).Fill();
            else ((RectTransform)SidUI.Monogram(frame.transform, hero.name, 208, SidUI.Sage).transform).At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(208, 208));
            var rim = SidUI.Icon(alex.transform, SidUI.Ring, new Color(1, 1, 1, 0.9f), 228);
            ((RectTransform)rim.transform).At(new Vector2(0, 0.5f), new Vector2(30, 0), new Vector2(228, 228));
            var who = SidUI.Label(alex.transform, hero.name, 40, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft, "Name");
            who.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(286, -92), new Vector2(-30, -34));
            var blurb = SidUI.Label(alex.transform, hero.blurb, 21, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "About");
            blurb.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(288, 80), new Vector2(-34, -100));
            var tip = SidUI.Panel(alex.transform, new Color(1, 1, 1, 0.65f), SidUI.Pill, "Wardrobe tip");
            ((RectTransform)tip.transform).Place(Vector2.zero, new Vector2(1, 0), new Vector2(286, 22), new Vector2(-28, 70));
            var tt = SidUI.Label(tip.transform, "Fancy a new look later? Try the dresser in your cottage or Coastal Threads.", 18, SidUI.Bold, SidUI.SageDark, TextAnchor.MiddleCenter);
            tt.rectTransform.Fill(10); tt.resizeTextForBestFit = true; tt.resizeTextMinSize = 13; tt.resizeTextMaxSize = tt.fontSize;
            var nameRow = SidUI.HStack(cr, 14); nameRow.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(44, 210), new Vector2(-44, 280));
            var nl = SidUI.Label(nameRow, "Your name", 24, SidUI.Heavy, SidUI.InkSoft); ((RectTransform)nl.transform).Size(184, 64);
            var field = SidUI.Panel(nameRow, Color.white, SidUI.Round, "Name"); ((RectTransform)field.transform).Size(0, 64).Flex(1);
            var input = field.gameObject.AddComponent<InputField>();
            var it = SidUI.Label(field.transform, "", 26, SidUI.Bold, SidUI.Ink); it.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(14, 4), new Vector2(-14, -4));
            var ph = SidUI.Label(field.transform, "Your name", 26, SidUI.Body, new Color(0.6f, 0.55f, 0.5f)); ph.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(14, 4), new Vector2(-14, -4));
            it.horizontalOverflow = ph.horizontalOverflow = HorizontalWrapMode.Overflow;
            it.verticalOverflow = ph.verticalOverflow = VerticalWrapMode.Truncate;
            input.textComponent = it; input.placeholder = ph; input.characterLimit = 16; it.supportRichText = false;
            input.text = SidSave.Settings.playerName == hero.name ? "" : SidSave.Settings.playerName;
            var line = SidUI.Label(cr, "A cottage by the sea, a little green car, and a fresh start.", 20, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleLeft);
            ((RectTransform)line.transform).Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(44, 128), new Vector2(-44, 190));
            var foot = SidUI.New("Footer", cr); foot.Place(Vector2.zero, new Vector2(1, 0), new Vector2(44, 30), new Vector2(-44, 104));
            SidUI.Footer(foot, "Back", () => { Destroy(I.creator); ShowMain(); }, "Begin your new life", () =>
            {
                string n = string.IsNullOrWhiteSpace(input.text) ? hero.name : input.text;
                SidSave.Settings.hero = SidLooks.LegacyAlexIndex; SidSave.Settings.modelId = SidLooks.DefaultModel;   // the title shows Alex next time
                SidGame.I.NewGame(n, look);
            }, out _, 70);
        }

        // ------------------------------------------------------------ pause
        public static void ShowPause()
        {
            Ensure();
            SidGame.I.SetMode(SidGame.GameMode.Paused);
            Time.timeScale = 0;
            var body = SidUI.Modal("Paused", out var root, 640, 810, SidSave.State.DayName + " · " + SidSave.State.Clock);
            I.pause = root;
            var col = SidUI.VStack(body, 14); col.Fill();
            SidUI.Button(col, "Resume", HidePause, SidUI.Style.Primary, 28, 0, 70);
            SidUI.Button(col, "Save game", () => { SidGame.I.SaveNow(true); }, SidUI.Style.Secondary, 26, 0, 64);
            string home = SidHousing.I && SidHousing.I.Active != null ? "my house" : "my cottage";
            SidUI.Button(col, "Unstuck me · back to " + home, () => { HidePause(); SidGame.I.ResetToHome(); }, SidUI.Style.Secondary, 24, 0, 64);
            SidUI.Button(col, "Settings", () => ShowSettings(() => { }), SidUI.Style.Secondary, 26, 0, 64);
            SidUI.Button(col, "Weather", SidWindows.Weather, SidUI.Style.Secondary, 26, 0, 64);
            SidUI.Button(col, "Controls", SidWindows.Controls, SidUI.Style.Secondary, 26, 0, 64);
            SidUI.Button(col, "Back to title", () => { HidePause(); SidGame.I.QuitToMenu(); }, SidUI.Style.Ghost, 24, 0, 58);
        }
        public static void HidePause()
        {
            Time.timeScale = 1;
            if (I && I.pause) Destroy(I.pause);
            if (I && I.settings) CloseSettings();
            SidGame.I.SetMode(SidGame.GameMode.Play);
        }

        // ------------------------------------------------------------ settings
        static void ShowSettings(Action back)
        {
            Ensure();
            if (I.settings) return;
            var body = SidUI.Modal("Settings", out var root, 1100, 860, null, CloseSettings);
            I.settings = root;
            SettingsPanel(body);
        }
        /// <summary>The settings card's cross, and Esc over it (title or pause): keep the choices and close.</summary>
        static void CloseSettings()
        {
            SidSave.SaveSettings(); SidGame.ApplySettings();
            if (I && I.settings) Destroy(I.settings);
        }

        public static void SettingsPanel(RectTransform parent)
        {
            var s = SidSave.Settings;
            var cols = SidUI.HStack(parent, 50, 0, TextAnchor.UpperLeft, true); cols.Fill();
            var a = SidUI.VStack(cols, 14); a.Flex(1, 1);
            var b = SidUI.VStack(cols, 14); b.Flex(1, 1);
            SidUI.Label(a, "SOUND", 20, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 30);
            Slider(a, "Music", s.music, v => s.music = v);
            Slider(a, "Effects", s.sfx, v => s.sfx = v);
            Slider(a, "Ambience", s.ambience, v => s.ambience = v);
            Slider(a, "Voice chat", s.voice, v => s.voice = v);
            SidUI.Label(a, "CONTROLS", 20, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 30);
            Slider(a, "Mouse speed", s.mouse / 2f, v => s.mouse = Mathf.Max(0.2f, v * 2f));
            Toggle(a, "Invert camera Y", s.invertY, v => s.invertY = v);
            Toggle(a, "Always jog (Shift to walk)", s.alwaysRun, v => s.alwaysRun = v);
            Toggle(a, "First-person view (C to switch)", s.firstPerson, v => { s.firstPerson = v; if (SidCamera.I) SidCamera.I.firstPerson = v; });
            SidUI.Label(b, "COMFORT & ACCESSIBILITY", 20, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 30);
            Slider(b, "Text size", (s.textScale - 0.8f) / 0.6f, v => s.textScale = 0.8f + v * 0.6f);
            // minimap: off, turning with the camera, or north kept at the top
            var mm = SidUI.HStack(b, 10); mm.Size(0, 64);
            SidUI.Label(mm, "Minimap", 24, SidUI.Bold, SidUI.Ink).rectTransform.Size(104, 58);
            var mapModes = new[] { "Off", "Turns", "North up" }; var mapButtons = new Button[3];
            void PaintMapModes() { int on = !s.showMinimap ? 0 : s.minimapNorthUp ? 2 : 1; for (int j = 0; j < 3; j++) { mapButtons[j].targetGraphic.color = j == on ? SidUI.Sage : SidUI.Cream; mapButtons[j].GetComponentInChildren<Text>().color = j == on ? Color.white : SidUI.Ink; } }
            for (int i = 0; i < 3; i++) { int k = i; mapButtons[i] = SidUI.Button(mm, mapModes[i], () => { s.showMinimap = k > 0; s.minimapNorthUp = k == 2; PaintMapModes(); }, SidUI.Style.Secondary, 22, 108, 58); }
            PaintMapModes();
            Toggle(b, "Reduce motion", s.reduceMotion, v => s.reduceMotion = v);
            Toggle(b, "Subtitles for voices", s.subtitles, v => s.subtitles = v);
            SidUI.Label(b, "GRAPHICS", 20, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 30);
            var row = SidUI.HStack(b, 10); row.Size(0, 64);
            var names = new[] { "Gentle", "Balanced", "Beautiful" };
            for (int i = 0; i < 3; i++) { int k = i; SidUI.Button(row, names[i], () => { s.quality = k; SidGame.ApplySettings(); SidHUD.I?.Toast("Graphics: " + names[k], SidUI.Sea, 2); }, s.quality == i ? SidUI.Style.Primary : SidUI.Style.Secondary, 22, 170, 58); }
            var fr = SidUI.HStack(b, 10); fr.Size(0, 64);
            SidUI.Label(fr, "Frame rate", 24, SidUI.Bold, SidUI.Ink).rectTransform.Size(160, 58);
            foreach (var cap in new[] { 30, 60 }) { int c = cap; SidUI.Button(fr, c + " FPS", () => { s.fps = c; SidGame.ApplySettings(); SidHUD.I?.Toast("Frame rate capped at " + c + " FPS", SidUI.Sea, 2); }, s.fps == cap ? SidUI.Style.Primary : SidUI.Style.Secondary, 22, 130, 58); }
            Toggle(b, "Fullscreen", Screen.fullScreen, v => Screen.fullScreen = v);
            SidUI.Label(b, "Text size changes apply to newly opened windows.", 18, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 30);
        }

        static void Slider(Transform parent, string label, float value, Action<float> set)
        {
            var row = SidUI.HStack(parent, 14); row.Size(0, 52);
            SidUI.Label(row, label, 24, SidUI.Bold, SidUI.Ink).rectTransform.Size(220, 50);
            var bg = SidUI.Panel(row, new Color(0, 0, 0, 0.1f), SidUI.Pill, "Track"); ((RectTransform)bg.transform).Size(260, 18);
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
        static void Toggle(Transform parent, string label, bool value, Action<bool> set)
        {
            var row = SidUI.HStack(parent, 14); row.Size(0, 52);
            var box = SidUI.Panel(row, value ? SidUI.Sage : new Color(0, 0, 0, 0.12f), SidUI.Pill, "Toggle"); ((RectTransform)box.transform).Size(76, 40);
            var knob = SidUI.Icon(box.transform, SidUI.Circle, Color.white, 32); var kr = (RectTransform)knob.transform;
            kr.anchorMin = kr.anchorMax = new Vector2(value ? 0.73f : 0.27f, 0.5f); kr.anchoredPosition = Vector2.zero;
            bool v = value;
            var btn = box.gameObject.AddComponent<Button>();
            btn.onClick.AddListener(() => { v = !v; set(v); box.color = v ? SidUI.Sage : new Color(0, 0, 0, 0.12f); kr.anchorMin = kr.anchorMax = new Vector2(v ? 0.73f : 0.27f, 0.5f); SidAudio.Click(); });
            SidUI.Label(row, label, 24, SidUI.Bold, SidUI.Ink).rectTransform.Size(400, 50);
        }
    }
}
