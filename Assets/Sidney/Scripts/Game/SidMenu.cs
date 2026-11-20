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
        string builtFor;                    // the account state the title's panel was built for (see RefreshMain)
        static readonly (Vector3 pos, Vector3 look, float hour)[] Tour = {
            (new Vector3(-150, 9, -13), new Vector3(-60, 3, 4), 11.0f),        // down Beacon Avenue under the bunting
            (new Vector3(55, 18, -55), new Vector3(-15, 2, 25), 13.5f),        // the harbour, wharf and park from the water
            (new Vector3(-118, 3, -70), new Vector3(-100, 2, -96), 10.0f),     // cottages on Bevan Avenue
            (new Vector3(-150, 22, 30), new Vector3(-120, 0, 55), 15.0f),      // a pocket garden behind the shops
            (new Vector3(20, 6, 140), new Vector3(60, 2, 185), 17.6f),         // marina in the late afternoon
            (new Vector3(-60, 3.5f, -10), new Vector3(-26, 3, 0), 19.4f) };    // golden hour at the roundabout

        static void Ensure() { if (!I) I = new GameObject("Menus").AddComponent<SidMenu>(); }
        void Awake() { SidAccount.Changed += AccountChanged; }
        void OnDestroy() { SidAccount.Changed -= AccountChanged; }
        static void AccountChanged() => RefreshMain();
        /// <summary>Shown on the title screen.</summary>
        public const string Version = "Update 2.0";

        /// <summary>The pause menu is open (its settings too).  Online the others see it: a paused player doesn't hold up the night.</summary>
        public static bool PauseOpen => I && I.pause;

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
            BuildMain(true);
        }

        /// <summary>Player accounts: rebuild the title's buttons (or its sign-in card) when the account changes, keeping
        /// the camera tour.  Only when something the panel shows changed, unless <paramref name="force"/>d (switching
        /// between the sign-in forms), so a half-typed form isn't wiped.</summary>
        public static void RefreshMain(bool force = false)
        {
            if (!I || !I.main || I.creator) return;
            if (!force && I.builtFor == AccountKey()) return;
            I.main.SetActive(false); Destroy(I.main); I.main = null;
            BuildMain();
            if (SidGame.I) SyncMode(SidGame.I.Mode);
        }
        // the text size setting is in the key too: the title's labels are sized when it is built
        static string AccountKey() => SidAccount.Current + "|" + SidAccount.Offline + "|" + SidAccount.Nametag + "|" + SidAccountUI.GateTab + "|" + (SidAccount.AgeBlock != null) + "|" + (SidAccount.CanPlay && SidSave.HasSave) + "|" + SidUI.Scale;

        /// <summary>Logo, ribbon, buttons and events, authored for a 1920x1080 canvas; scaled down as one block to fit shorter or ultrawide windows.</summary>
        static readonly Vector2 TitleBlock = new Vector2(700, 1010);
        const float ColumnWidth = 440;
        static SidTitleFx fx;
        static float fxDelay;

        static void BuildMain(bool intro = false)
        {
            I.builtFor = AccountKey();
            var r = SidUI.New("Main menu", SidUI.RootRT); r.Fill(); I.main = r.gameObject;
            // the finishing touches: things ease in when the title opens, blossom petals drift past
            fx = r.gameObject.AddComponent<SidTitleFx>(); fx.Begin(intro); fxDelay = 0.35f;
            var block = SidUI.New("Title block", r); block.At(new Vector2(0, 1), Vector2.zero, TitleBlock);
            var fit = block.gameObject.AddComponent<SidScreenFit>(); fit.designSize = TitleBlock; fit.Refresh();
            // the clay logo, with a cream ribbon underneath
            var logoSprite = Resources.Load<Sprite>("UI/logo");
            if (logoSprite)
            {
                var logo = (RectTransform)SidUI.Icon(block, logoSprite, Color.white, 600).transform;
                logo.At(new Vector2(0, 1), new Vector2(34, -6), new Vector2(660, 370));
                logo.pivot = new Vector2(0.5f, 0.5f); logo.anchoredPosition = new Vector2(34 + 330, -6 - 185);    // pops and bobs about its middle
                fx.Logo(logo);
            }
            else
            {
                var title = SidUI.Label(block, "Sidney Harbour", 100, SidUI.Heavy, SidUI.Hex("#3E7FA6"), TextAnchor.UpperLeft);
                ((RectTransform)title.transform).Place(new Vector2(0, 1), new Vector2(0, 1), new Vector2(70, -220), new Vector2(660, -60));
                SidUI.OneLine(title, 590, 160);
            }
            var ribbon = SidUI.Panel(block, SidUI.Hex("#FBEFD9"), SidUI.Pill, "Ribbon", true);
            var rr = ((RectTransform)ribbon.transform).At(new Vector2(0, 1), new Vector2(78, -360), new Vector2(580, 58));
            var edge = ribbon.gameObject.AddComponent<Outline>(); edge.effectColor = SidUI.Hex("#B98A60"); edge.effectDistance = new Vector2(2, -2);
            var tag = SidUI.Label(rr, "A cozy life by the sea  ·  Sidney, British Columbia", 30, SidUI.Hand, SidUI.Hex("#8A5A3C"), TextAnchor.MiddleCenter);
            ((RectTransform)tag.transform).Fill(6);
            // one line, clear of the pill's rounded ends, whatever the text size setting
            SidUI.OneLine(tag, 580 - 2 * 28, 58 - 12 + 2);
            fx.Add(rr, SidTitleFx.Kind.Fade, 0.25f);
            // one big Play (the Play together window: SidOnline.ShowPlay; a brand-new player is first offered the
            // tutorial), the tutorial under it, settings and quit side by side underneath
            var col = SidUI.VStack(block, 16, 0, TextAnchor.UpperLeft, true);
            bool profile = SidAccount.CanPlay && !SidAccount.Automated;
            col.At(new Vector2(0, 1), new Vector2(84, -452), new Vector2(ColumnWidth, 380));
            if (SidAccount.CanPlay)
            {
                MenuButton(col, "Play", "play", () => SidTutorial.BeforePlay(SidOnline.ShowPlay), true, false, "Join friends online · solo available too");
                MenuButton(col, "Play tutorial", "pin", SidTutorial.StartFromTitle, false);
            }
            else SidAccountUI.Gate(r);                   // nobody plays without an account: the sign-in card on the right
            var row = SidUI.HStack(col, 12); row.Size(ColumnWidth, 56);
            MenuButton(row, "Settings", "gear", () => ShowSettings(null), false, true);
            MenuButton(row, "Quit", "door", Application.Quit, false, true);
            // under the buttons, what's on in Sidney (placeholder events for now)
            if (SidAccount.CanPlay) fx.Add(SidTitleEvents.Card(block, new Vector2(84, -742)), SidTitleFx.Kind.Slide, fxDelay + 0.05f);
            // top right: who you are, and what your friends are up to
            if (profile) { SidAccountUI.Chip(r); fx.Add((RectTransform)r.GetChild(r.childCount - 1), SidTitleFx.Kind.Fade, 0.6f); }
            // the title audit (automated, no account) lays the friends card out too, in its waiting state
            if (profile || SidAccount.Automated && SidSave.Arg("-sidneyTitleAudit") != null) fx.Add(SidTitleFriends.Card(r), SidTitleFx.Kind.Fade, 0.7f);
            var ver = SidUI.Label(r, Version + " · made in British Columbia with love", 18, SidUI.Bold, new Color(1, 1, 1, 0.9f), TextAnchor.LowerRight); ver.gameObject.AddComponent<Shadow>().effectColor = new Color(0, 0, 0, 0.45f);
            ((RectTransform)ver.transform).Place(new Vector2(0.5f, 0), new Vector2(1, 0), new Vector2(0, 20), new Vector2(-30, 60));
            fx.Add(ver.rectTransform, SidTitleFx.Kind.Fade, 0.9f);
            if (profile) SidAccountUI.AskLegacy();
        }

        /// <summary>A title button on a soft shadow, sliding in with the others.  <paramref name="compact"/> ones share a row.
        /// With a <paramref name="sub"/> line it is the hero button (Play): taller, a cream rim and a warm glow.</summary>
        static Button MenuButton(Transform parent, string label, string icon, Action onClick, bool primary, bool compact = false, string sub = null)
        {
            bool hero = sub != null;
            float width = compact ? (ColumnWidth - 12) / 2 : ColumnWidth, height = compact ? 56 : hero ? 104 : primary ? 74 : 62;
            // the column lays out the slot; the button floats in it, so it can slide in without fighting the layout
            var slot = SidUI.New("Slot " + label, parent); slot.Size(width, height);
            var inner = SidUI.New("Float", slot); inner.Fill();
            var sh = SidUI.New("Shadow", inner); sh.Place(Vector2.zero, Vector2.one, new Vector2(-16, -24), new Vector2(16, 6));
            var si = sh.gameObject.AddComponent<Image>(); si.sprite = SidUI.Soft; si.type = Image.Type.Sliced; si.color = new Color(0.22f, 0.12f, 0.08f, 0.32f); si.raycastTarget = false;
            if (hero)
            {
                // a warm halo round a cream rim (SidUI.Soft is a shadow sprite: it can't be tinted light)
                var glow = SidUI.Panel(inner, new Color(1f, 0.84f, 0.45f, 0.32f), SidUI.Pill, "Glow"); glow.raycastTarget = false;
                ((RectTransform)glow.transform).Place(Vector2.zero, Vector2.one, new Vector2(-12, -12), new Vector2(12, 12));
                var rim = SidUI.Panel(inner, SidUI.Hex("#FFF8EA"), SidUI.Pill, "Rim"); rim.raycastTarget = false;
                ((RectTransform)rim.transform).Place(Vector2.zero, Vector2.one, new Vector2(-5, -5), new Vector2(5, 5));
            }
            var b = SidUI.Button(inner, "", onClick, primary ? SidUI.Style.Primary : SidUI.Style.Secondary, 30, 0, 0);
            ((RectTransform)b.transform).Fill();
            b.name = "Button " + label;
            fx.Add(inner, SidTitleFx.Kind.Slide, fxDelay); fxDelay += 0.07f;
            var face = b.targetGraphic.transform;
            var sp = Resources.Load<Sprite>("UI/icon_" + icon);
            var ink = primary ? Color.white : SidUI.Hex("#6B4A3A");
            float iconSize = compact ? 28 : 34, iconX = compact ? 22 : hero ? 38 : 30, textX = compact ? 62 : hero ? 112 : 84;
            if (hero) { var disc = SidUI.Icon(face, SidUI.Circle, new Color(1, 1, 1, 0.25f), 64); ((RectTransform)disc.transform).At(new Vector2(0, 0.5f), new Vector2(23, 0), new Vector2(64, 64)); }
            if (sp) { var ic = SidUI.Icon(face, sp, ink, iconSize); ((RectTransform)ic.transform).At(new Vector2(0, 0.5f), new Vector2(iconX, 0), new Vector2(iconSize, iconSize)); }
            var t = SidUI.Label(face, label, hero ? 46 : primary ? 30 : compact ? 25 : 27, SidUI.Heavy, primary ? Color.white : SidUI.Ink, TextAnchor.MiddleLeft);
            ((RectTransform)t.transform).Place(hero ? new Vector2(0, 0.4f) : Vector2.zero, Vector2.one, new Vector2(textX, 0), new Vector2(-16, 0));
            SidUI.OneLine(t, width - textX - 16 - (primary ? 64 : 0), (hero ? height * 0.6f : height) - 5 + 3);     // clear of the sprout; never two lines at large text
            if (hero)
            {
                var line = SidUI.Label(face, sub, 17, SidUI.Bold, new Color(1, 1, 1, 0.95f), TextAnchor.UpperLeft, "Play hint");
                line.rectTransform.Place(Vector2.zero, new Vector2(1, 0.4f), new Vector2(textX + 20, 0), new Vector2(-16, 2));
                SidUI.OneLine(line, width - textX - 20 - 16, height * 0.4f);
                var dot = SidUI.Icon(face, SidUI.Circle, SidUI.Hex("#B8F5CF"), 10);
                ((RectTransform)dot.transform).At(new Vector2(0, 0.4f), new Vector2(textX + 3, -line.preferredHeight * 0.5f - 1), new Vector2(10, 10));
            }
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
            foreach (var g in new[] { I.main, I.creator, I.pause, I.settings })
                if (g) { g.SetActive(false); Destroy(g); }
            I.main = I.creator = I.pause = I.settings = null;
        }

        internal static void SyncMode(SidGame.GameMode mode)
        {
            if (!I) return;
            if (mode != SidGame.GameMode.Menu && mode != SidGame.GameMode.Paused && mode != SidGame.GameMode.Window)
            { HideAll(); return; }
            bool menu = mode == SidGame.GameMode.Menu, paused = mode == SidGame.GameMode.Paused;
            if (I.main) I.main.SetActive(menu && !I.creator && !I.settings);
            if (I.creator) I.creator.SetActive(menu && !I.settings);
            if (I.pause) I.pause.SetActive(paused && !I.settings);
            if (I.settings) I.settings.SetActive(menu || paused);
        }

        // ------------------------------------------------------------ character creator
        /// <summary>A new life: choose your name. Other looks are found later in
        /// the wardrobe (your dresser at home, Coastal Threads, the phone's Actions).</summary>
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
            var cr = ((RectTransform)card.transform).At(new Vector2(0, 0.5f), new Vector2(36, 0), new Vector2(1000, 460));
            var fit = card.gameObject.AddComponent<SidScreenFit>(); fit.designSize = cr.sizeDelta; fit.Refresh();
            var t = SidUI.Label(cr, "Who's moving to Sidney?", 46, SidUI.Title, SidUI.Ink, TextAnchor.UpperLeft);
            float titleHeight = SidUI.TextHeight(t, 912);
            t.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(44, -32 - titleHeight), new Vector2(-44, -32));
            // player accounts: the town knows you by your (unique) nametag; it is changed in My profile
            bool account = SidAccount.Current == SidAccount.Status.Ready && !SidAccount.Automated;
            var sub = SidUI.Label(cr, account ? "Everyone in Sidney will know you by your nametag. Make yourself at home." : "Tell the town your name, then make yourself at home.", 22, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft);
            float subtitleTop = 40 + titleHeight, subtitleHeight = SidUI.TextHeight(sub, 912);
            sub.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(44, -subtitleTop - subtitleHeight), new Vector2(-44, -subtitleTop));
            // Keep the name row clear of the measured heading, including larger text settings.
            fit.designSize = new Vector2(1000, Mathf.Max(460, subtitleTop + subtitleHeight + 32 + 280));
            fit.Refresh();
            var nameRow = SidUI.HStack(cr, 14); nameRow.Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(44, 210), new Vector2(-44, 280));
            var nl = SidUI.Label(nameRow, "Your name", 24, SidUI.Heavy, SidUI.InkSoft); ((RectTransform)nl.transform).Size(184, 64);
            var field = SidUI.Panel(nameRow, Color.white, SidUI.Round, "Name"); ((RectTransform)field.transform).Size(0, 64).Flex(1);
            var input = field.gameObject.AddComponent<InputField>();
            var it = SidUI.Label(field.transform, "", 26, SidUI.Bold, SidUI.Ink); it.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(14, 4), new Vector2(-14, -4));
            var ph = SidUI.Label(field.transform, "Your name", 26, SidUI.Body, new Color(0.6f, 0.55f, 0.5f)); ph.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(14, 4), new Vector2(-14, -4));
            it.horizontalOverflow = ph.horizontalOverflow = HorizontalWrapMode.Overflow;
            it.verticalOverflow = ph.verticalOverflow = VerticalWrapMode.Truncate;
            input.textComponent = it; input.placeholder = ph; input.characterLimit = 16; it.supportRichText = false;
            var hero = SidLooks.Heroes[0];
            input.text = SidSave.Settings.playerName == hero.name ? "" : SidSave.Settings.playerName;
            if (account) { nl.text = "Nametag"; input.characterLimit = SidNametag.Max; input.text = SidAccount.Nametag; input.interactable = false; }
            var line = SidUI.Label(cr, account ? "A cottage by the sea, a little green car, and a fresh start. You can change your nametag in My profile."
                : "A cottage by the sea, a little green car, and a fresh start.", 20, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleLeft);
            ((RectTransform)line.transform).Place(new Vector2(0, 0), new Vector2(1, 0), new Vector2(44, 128), new Vector2(-44, 190));
            var foot = SidUI.New("Footer", cr); foot.Place(Vector2.zero, new Vector2(1, 0), new Vector2(44, 30), new Vector2(-44, 104));
            SidUI.Footer(foot, "Back", () => { Destroy(I.creator); ShowMain(); }, "Begin your new life", () =>
            {
                string n = account ? SidAccount.Nametag : string.IsNullOrWhiteSpace(input.text) ? hero.name : input.text;
                SidSave.Settings.hero = SidLooks.LegacyAlexIndex; SidSave.Settings.modelId = SidLooks.DefaultModel;   // the title shows Alex next time
                SidGame.I.NewGame(n, look);
            }, out _, 70);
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
                    SidSettingsUI.Slider(content, "Mouse speed", s.mouse / 2f, v => s.mouse = Mathf.Max(.2f, v * 2f));
                    SidSettingsUI.Toggle(content, "Invert camera Y", s.invertY, v => s.invertY = v);
                    SidSettingsUI.Toggle(content, "Always jog (Shift to walk)", s.alwaysRun, v => s.alwaysRun = v);
                    SidSettingsUI.Toggle(content, "First-person view (C to switch)", s.firstPerson, v => { s.firstPerson = v; if (SidCamera.I) SidCamera.I.firstPerson = v; });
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
