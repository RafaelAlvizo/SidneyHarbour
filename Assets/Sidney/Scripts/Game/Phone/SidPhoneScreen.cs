using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using static SidneyHarbor.Game.SidPhoneKit;

namespace SidneyHarbor.Game
{
    /// <summary>The in-game Phone and the HUD around it (SH-051), built in UI Toolkit from the approved phone prototype (a 1920 x 1080
    /// stage: src/App.tsx, screens/Hud.tsx, Phone.tsx, PhoneApps.tsx, Inventory.tsx, Friends.tsx) and, for Add Friends, the three
    /// attached design frames.  This document holds the HUD's Menu, Quest and Phone tiles, clock and banners; the phone
    /// with its eight apps (Call My Car and Wallet open inside it); and the full-screen Inventory and Friends pages with the Add Friends
    /// window; and (SH-073, Day's updated design) the Quests window with its Home Tasks and Town Tasks.  The minimap stays on the uGUI HUD (SidHUD: its route line and pins), restyled to the design.
    /// The older tabbed phone (Map, Journal, Jobs, Mystery, Actions: <see cref="SidPhoneTabs"/>) still serves the
    /// keys that open those tabs; <see cref="SidPhone"/> sends each request to the right one.
    /// Partial: core here; the HUD in .Hud.cs; the phone in .Home.cs; Quests in .Quests.cs; pages in .Pages.cs (Inventory) and .Friends.cs (Friends, Add Friends).</summary>
    public sealed partial class SidPhoneScreen : MonoBehaviour
    {
        public static SidPhoneScreen I;
        /// <summary>Automated checks: the prototype's people (nine friends, five requests, search results) instead of the account's.</summary>
        public static bool Demo;
        static PanelSettings panelSettings;

        UIDocument doc;
        VisualElement stage;
        bool built;
        readonly SidPhoneMotion motion = new SidPhoneMotion();
        Func<bool> escape;
        /// <summary>Named controls for the automated checks (<see cref="Press"/>).</summary>
        readonly Dictionary<string, Action> controls = new Dictionary<string, Action>();

        // the phone session: up (Phone mode), the in-phone app, the full-screen page
        bool open, suspended;
        string phoneApp, page;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { I = null; Demo = false; panelSettings = null; portraits.Clear(); nations.Clear(); asked.Clear(); }

        // ------------------------------------------------------------ creation
        /// <summary>Made once with the HUD (SidHUD.Create).</summary>
        public static void Create()
        {
            if (I) return;
            var go = new GameObject("Phone HUD");
            go.SetActive(false);
            DontDestroyOnLoad(go);
            var d = go.AddComponent<UIDocument>();
            d.panelSettings = Settings();
            I = go.AddComponent<SidPhoneScreen>();
            I.doc = d;
            go.SetActive(true);
        }

        /// <summary>The prototype's 1920 x 1080 stage, scaled so all of it always shows (Expand: a window shorter than 16:9 still has 1080
        /// units of height); over the uGUI HUD (canvas 10) and under Play Together (15), Settings (20) and the profile (21).</summary>
        static PanelSettings Settings()
        {
            if (panelSettings) return panelSettings;
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.name = "Phone panel settings";
            panelSettings.hideFlags = HideFlags.HideAndDontSave;
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1920, 1080);
            panelSettings.screenMatchMode = PanelScreenMatchMode.Expand;
            panelSettings.sortingOrder = 11;
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("UI/Phone/SidPhoneTheme");
            return panelSettings;
        }

        void OnEnable()
        {
            escape = Escape;
            SidGame.EscapeHandlers.Add(escape);
            SidFriends.Changed += FriendsChanged;
            Build();
        }
        void OnDisable()
        {
            SidGame.EscapeHandlers.Remove(escape);
            SidFriends.Changed -= FriendsChanged;
        }
        void OnDestroy() { if (I == this) I = null; ForgetHousePhotos(); }

        void Build()
        {
            if (built || doc == null || doc.rootVisualElement == null) return;
            built = true;
            var root = doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            var sheet = Resources.Load<StyleSheet>("UI/Phone/SidPhone");
            if (sheet) root.styleSheets.Add(sheet); else Debug.LogError("phone: Resources/UI/Phone/SidPhone.uss is missing");
            stage = E("ph-root", root, "Phone stage");
            BuildHud();
            BuildPhone();
            BuildQuests();
            BuildCorner();
            BuildInventory();
            BuildFriends();
            stage.RegisterCallback<GeometryChangedEvent>(_ => FitPages());
        }

        // ------------------------------------------------------------ the facade's calls (SidPhone)
        public static bool IsOpen => I && I.open;
        /// <summary>Open the phone (Play mode only, never on the practice meadow) on <paramref name="which"/>: null or "home" for the
        /// apps; "inventory" / "bag", "friends", "add-friends", "requests", "wallet", "car", "house"; "quests" for the Quests window.</summary>
        public static void Open(string which)
        {
            if (!I) return;
            I.Build();
            I.OpenPhone(which);
        }
        /// <summary>Put everything away (back to Play).</summary>
        public static void Close() { if (I) I.CloseAll(true); }
        internal static void SyncMode(SidGame.GameMode mode) { if (I) I.Sync(mode); }

        /// <summary>The pointer is on a control of this document (SidPov.PointerOverUI: a click there is not a click in the world).</summary>
        public static bool PointerOver
        {
            get
            {
                if (!I || I.doc == null) return false;
                var root = I.doc.rootVisualElement;
                if (root?.panel == null) return false;
                Vector2 sp = Input.mousePosition; sp.y = Screen.height - sp.y;
                var picked = root.panel.Pick(RuntimePanelUtils.ScreenToPanel(root.panel, sp));
                return picked != null && picked != root;
            }
        }

        /// <summary>A text field here has the keyboard (Add Friends' search): game keys must leave it alone.</summary>
        public static bool Typing
        {
            get
            {
                if (!I || I.doc == null || I.doc.rootVisualElement?.panel == null) return false;
                var f = I.doc.rootVisualElement.panel.focusController?.focusedElement as VisualElement;
                return f != null && (f is TextField || f.GetFirstAncestorOfType<TextField>() != null);
            }
        }

        /// <summary>P puts the phone away as well as bringing it up: on its home screen and in its apps, not on a page, in the Quests
        /// window or while typing.</summary>
        public static bool PCloses => I && I.open && !I.suspended && I.phoneUp && I.page == null && !I.questsUp && !Typing;

        void OpenPhone(string which)
        {
            var g = SidGame.I;
            if (!g || !g.Started || (g.Mode != SidGame.GameMode.Play && g.Mode != SidGame.GameMode.Phone)) return;
            if (SidTutorial.Active) { SidTutorial.NotHere(); return; }       // the tour: the phone waits until it is over
            which = (which ?? "").Trim().ToLowerInvariant();
            if (!open)
            {
                open = true; suspended = false;
                if (g.Mode != SidGame.GameMode.Phone) g.SetMode(SidGame.GameMode.Phone);
                HideBanner(hudBanner);
            }
            // the Quests window is part of this session, with the phone itself put away
            if (which == "quests") { ClosePage(); CloseApp(); ShowPhone(false); ShowQuests(true); return; }
            ShowQuests(false);
            if (!phoneUp) { SidAudio.Play("phone", 0.5f, true); ShowPhone(true); }
            switch (which)
            {
                case "inventory": case "bag": OpenPage("inventory"); break;
                case "friends": OpenPage("friends"); break;
                case "requests": OpenPage("friends", tab: "requests"); break;
                case "add-friends": case "addfriends": OpenPage("friends", addFriends: true); break;
                case "wallet": ClosePage(); OpenApp("wallet"); break;
                case "car": case "call-my-car": ClosePage(); OpenApp("car"); break;
                case "house": case "my-house": ClosePage(); OpenApp("house"); break;
                default: ClosePage(); CloseApp(); break;
            }
        }

        /// <summary>Close the page, the app and the phone together (the prototype's closeAll).</summary>
        void CloseAll(bool setMode)
        {
            if (!open) return;
            open = false; suspended = false;
            CloseAddFriends(false);
            ClosePage();
            CloseApp();
            ShowQuests(false);
            ShowPhone(false);
            Blur();
            var g = SidGame.I;
            if (setMode && g && g.Mode == SidGame.GameMode.Phone) g.SetMode(SidGame.GameMode.Play);
        }

        /// <summary>A window can cover the phone and give it back (Window mode); any other mode ends the phone session.</summary>
        void Sync(SidGame.GameMode mode)
        {
            if (!open) return;
            if (mode == SidGame.GameMode.Phone) { if (suspended) { suspended = false; stage.style.display = DisplayStyle.Flex; if (questsUp) SidPauseBlur.Begin(); } return; }
            if (mode == SidGame.GameMode.Window) { suspended = true; Blur(); stage.style.display = DisplayStyle.None; if (questsUp) SidPauseBlur.End(); return; }
            stage.style.display = DisplayStyle.Flex;
            CloseAll(false);
        }

        /// <summary>Esc: the Add Friends window first, then (SidWindows' Phone case) the whole phone.</summary>
        bool Escape()
        {
            if (!open || suspended || !SidGame.I || SidGame.I.Mode != SidGame.GameMode.Phone) return false;
            if (addfOpen) { CloseAddFriends(true); return true; }
            return false;
        }

        void Blur()
        {
            var f = doc != null ? doc.rootVisualElement?.panel?.focusController?.focusedElement as VisualElement : null;
            f?.Blur();
        }

        // ------------------------------------------------------------ every frame
        void Update()
        {
            if (!built) { Build(); if (!built) return; }
            motion.Tick();
            var g = SidGame.I;
            SidTasks.Tick();
            UpdateHud(g);
            UpdateQuests(g);
            UpdatePhone();
            UpdatePages();
            UpdateBanners();
        }

        // ------------------------------------------------------------ banners (car arrived, waves, requests sent, notes)
        sealed class BannerInfo { public float until; public VisualElement el; }
        readonly List<BannerInfo> banners = new List<BannerInfo>();

        /// <summary>The Hud's banner: a tile (green or blue, with its picture) and two lines, popping up from the slot's edge.  One per
        /// slot: a new one replaces the one showing.</summary>
        VisualElement ShowBanner(VisualElement slot, string tone, string picture, string title, string sub, float seconds = 4.5f, float delay = 0, bool fromTop = false)
        {
            foreach (var b in banners.ToArray()) if (b.el.parent == slot) HideBanner(b.el);
            var banner = E("banner", slot, "Banner");
            var tile = E("banner__tile banner__tile--" + tone, banner);
            if (tone == "green") Dots("ink", tile);
            VisualElement art;
            if (picture == "wave") { art = Pic("wave", tile, "banner__wave"); }
            else art = Pic(picture, tile, "ph-pic banner__art" + (picture == "friend-add" ? " banner__art--tall" : ""));
            var copy = E("banner__copy", banner);
            T(title, "t-h6-alt banner__title", copy, "Banner title");
            T(sub, "t-p-md banner__sub", copy, "Banner text");
            float from = fromTop ? -90 : 90;
            motion.Set(banner, y: from, scale: 0.86f, opacity: 0);
            motion.To(banner, SidPhoneMotion.Pop, y: 0, scale: 1, opacity: 1, delay: delay);
            if (picture == "wave") StartCoroutine(motion.Keys(art, SidPhoneMotion.P.Rotate, new[] { 0f, 18, -10, 14, -6, 0 }, 0.62f));
            banners.Add(new BannerInfo { el = banner, until = Time.unscaledTime + delay + seconds });
            if (slot == hudBannerSlot) hudBanner = banner;
            return banner;
        }

        void HideBanner(VisualElement banner)
        {
            if (banner == null || banner.parent == null) return;
            int i = banners.FindIndex(b => b.el == banner);
            if (i >= 0) banners.RemoveAt(i);
            bool top = banner.parent.ClassListContains("banner-slot--top");
            motion.Tween(banner, 0.18f, SidPhoneMotion.EaseIn, y: top ? -40 : 40, scale: 0.94f, opacity: 0);
            banner.schedule.Execute(() => { motion.Forget(banner); banner.RemoveFromHierarchy(); }).StartingIn(220);
            if (banner == hudBanner) hudBanner = null;
        }

        void UpdateBanners()
        {
            float now = Time.unscaledTime;
            for (int i = banners.Count - 1; i >= 0; i--)
                if (now > banners[i].until) HideBanner(banners[i].el);
        }

        /// <summary>The car called from the phone (or from anywhere: SidCarCall) has parked: "Your car has arrived!" on the HUD.</summary>
        public static void CarArrived(Vector3 where)
        {
            if (!I || !I.built) return;
            string place = SidMapMarkers.WhereIs(where);
            string line = string.IsNullOrEmpty(place) ? "Parked right beside you."
                : place.StartsWith("Near ", StringComparison.Ordinal) ? "Parked right beside you, near " + place.Substring(5) + "."
                : "Parked right beside you at " + place + ".";
            I.ShowBanner(I.hudBannerSlot, "green", "car", "Your car has arrived!", line, 6f, 0.5f);
        }

        /// <summary>A note from the phone while it is up: from the top, clear of the phone.</summary>
        void PhoneNote(string tone, string picture, string title, string sub, float seconds = 4.5f)
            => ShowBanner(phoneBannerSlot, tone, picture, title, sub, seconds, 0, true);

        // ------------------------------------------------------------ the automated checks
        void Reg(string id, Action a) { controls[id] = a; }

        /// <summary>Press a named control as a click would ("menu", "quest", "toggle", "corner", "quests:tab:town", "quests:act:bank", "quests:bonus",
        /// "quests:close", "app:wallet", "home", "car:summon", "wallet:send", "house:pick:<design>", "house:use", "house:realty", "help:controls", "help:tutorial", "page:back",
        /// "page:close", "inv:tab:food", "inv:slot:2", "friends:tab:requests", "friends:sort", "friends:add", "friends:wave:0",
        /// "req:accept:0", "req:decline:0", "addf:close", "addf:send:0"...).  False when there is no such control right now.</summary>
        public static bool Press(string id)
        {
            if (!I || !I.controls.TryGetValue(id, out var a) || a == null) return false;
            a();
            return true;
        }
        /// <summary>Type into Add Friends' search, as the keyboard would.</summary>
        public static void TypeSearch(string text) { if (I && I.addfInput != null) { I.addfInput.value = text; I.SearchSoon(0.05f); } }

        /// <summary>Where the phone is: "closed", "home", "app:car", "app:wallet", "app:house", "app:help", "page:inventory", "page:friends", "add-friends", "quests".</summary>
        public static string State => !I || !I.open ? "closed" : I.questsUp ? "quests" : I.addfOpen ? "add-friends" : I.page != null ? "page:" + I.page : I.phoneApp != null ? "app:" + I.phoneApp : "home";
        /// <summary>Every animation has come to rest (the checks wait for it before a picture).</summary>
        public static bool Settled => I && !I.motion.IsMoving(I.phone) && !I.motion.IsMoving(I.questsCard) && !I.PageMoving;
        /// <summary>The text of a named label, for the checks ("Quest text", "Clock text", "Wallet amount"...).</summary>
        public static string TextOf(string name) => I && I.stage != null ? I.stage.Q<Label>(name)?.text : null;
        /// <summary>A named element (panel pixels are the design's 1920 x 1080), for the checks.</summary>
        public static VisualElement Element(string name) => I && I.stage != null ? I.stage.Q(name) : null;
        /// <summary>The panel's root, for the checks' pictures of where things sit.</summary>
        public static VisualElement Stage => I ? I.stage : null;
        /// <summary>Whether the HUD pieces are showing (Menu, Quest, the clock and Phone come and go together).</summary>
        public static bool HudShowing => I && I.hudShown;
        /// <summary>How many pieces are animating (0 when everything is at rest).</summary>
        public static int Animating => I ? I.motion.Moving : 0;
        public static bool ButtonShowing => I && I.hudShown;
        /// <summary>The bottom-right "Close ESC" is up.</summary>
        public static bool CornerShowing => I && I.cornerShown;
    }
}
