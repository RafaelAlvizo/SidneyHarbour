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
    /// attached design frames.  This document holds the HUD's quest card, clock, the Phone / Close button and its banners; the phone
    /// with its eight apps (Call My Car and Wallet open inside it); and the full-screen Inventory and Friends pages with the Add Friends
    /// window.  The minimap stays on the uGUI HUD (SidHUD: its route line and pins), restyled to the design.
    /// The older tabbed phone (Map, Journal, Jobs, Mystery, Actions: <see cref="SidPhoneTabs"/>) still serves the Quests app and the
    /// keys that open those tabs; <see cref="SidPhone"/> sends each request to the right one.
    /// Partial: core and HUD here; the phone in .Home.cs; pages in .Pages.cs (Inventory) and .Friends.cs (Friends, Add Friends).</summary>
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
        void OnDestroy() { if (I == this) I = null; }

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
            BuildToggle();
            BuildInventory();
            BuildFriends();
            stage.RegisterCallback<GeometryChangedEvent>(_ => FitPages());
        }

        // ------------------------------------------------------------ the facade's calls (SidPhone)
        public static bool IsOpen => I && I.open;
        /// <summary>Open the phone (Play mode only, never on the practice meadow) on <paramref name="which"/>: null or "home" for the
        /// apps; "inventory" / "bag", "friends", "add-friends", "requests", "wallet", "car".</summary>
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
                SidAudio.Play("phone", 0.5f, true);
                SetChores(false);
                HideBanner(hudBanner);
                ShowPhone(true);
                SetToggle(true);
            }
            switch (which)
            {
                case "inventory": case "bag": OpenPage("inventory"); break;
                case "friends": OpenPage("friends"); break;
                case "requests": OpenPage("friends", tab: "requests"); break;
                case "add-friends": case "addfriends": OpenPage("friends", addFriends: true); break;
                case "wallet": ClosePage(); OpenApp("wallet"); break;
                case "car": case "call-my-car": ClosePage(); OpenApp("car"); break;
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
            ShowPhone(false);
            SetToggle(false);
            Blur();
            var g = SidGame.I;
            if (setMode && g && g.Mode == SidGame.GameMode.Phone) g.SetMode(SidGame.GameMode.Play);
        }

        /// <summary>A window can cover the phone and give it back (Window mode); any other mode ends the phone session.</summary>
        void Sync(SidGame.GameMode mode)
        {
            if (!open) return;
            if (mode == SidGame.GameMode.Phone) { if (suspended) { suspended = false; stage.style.display = DisplayStyle.Flex; } return; }
            if (mode == SidGame.GameMode.Window) { suspended = true; Blur(); stage.style.display = DisplayStyle.None; return; }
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
            UpdateHud(g);
            UpdatePhone();
            UpdatePages();
            UpdateBanners();
        }

        // ------------------------------------------------------------ the HUD: quest, clock, the Phone button
        VisualElement hud, quest, clock, questBadge;
        Label questText, questBadgeText, clockText;
        Alt toggle;
        VisualElement toggleBox;
        bool hudShown, toggleShown, toggleClosing;
        float hudReadAt; string shownQuest = "\u0001", shownClock; int shownQuestCount = -1;   // a mark no quest has, so the first frame applies
        VisualElement hudBannerSlot, hudBanner;
        // SH-053: the card steps away inside a shop; at home a click on it opens the list of today's chores still to do
        VisualElement questHit, questMore, choreList, choreRows;
        Label choreHead, choreFoot;
        bool questAway, choresCan, choresOpen; string shownChores = "\u0001";
        /// <summary>The chores list under the quest card (the checks): it can be opened here, it is open, its rows.</summary>
        public static bool ChoresCanOpen => I && I.choresCan;
        public static bool ChoresOpen => I && I.choresOpen;
        public static int ChoreRows => I && I.choreRows != null ? I.choreRows.childCount : 0;
        /// <summary>The quest card is put away (inside a shop).</summary>
        public static bool QuestAway => I && I.questAway;

        void BuildHud()
        {
            hud = E("hud", stage, "HUD");
            var top = E("hud__top", hud);
            quest = E("quest", top, "Quest");
            var description = E("quest__description", quest);
            var surface = E("quest__surface", description);
            questText = T("", "t-p-lg-bold quest__text", surface, "Quest text");
            var icon = E("quest__icon", quest);
            var fill = E("quest__icon-fill", icon);
            Icon("deno", fill);
            questBadge = E("quest__badge", quest);
            questBadgeText = T("", "t-p-lg-bold", questBadge);
            // at home and in the street: the card is a button (a caret says so), and the chores still to do hang under it, in the card's own dress
            questMore = E("quest__more", quest, "Quest more");
            Icon("caret-down", questMore, "ph-icon--16");
            questHit = E("quest__hit", quest, "Quest button");
            questHit.AddManipulator(new Clickable(() => { if (choresCan) { SidAudio.Click(); SetChores(!choresOpen); } }));
            questHit.RegisterCallback<PointerEnterEvent>(_ => { if (choresCan) { quest.AddToClassList("quest--hover"); SidAudio.Hover(); } });
            questHit.RegisterCallback<PointerLeaveEvent>(_ => quest.RemoveFromClassList("quest--hover"));
            Reg("quest", () => { if (choresCan) SetChores(!choresOpen); });
            choreList = E("chores", quest, "Chore list");
            choreList.pickingMode = PickingMode.Position;           // (a click on the list is not a click on the room behind it)
            var choreSurface = E("chores__surface", choreList);
            choreHead = T("To do today", "t-p-md-bold chores__head", choreSurface, "Chore list title");
            choreRows = E("chores__rows", choreSurface, "Chore rows");
            choreFoot = T("", "t-p-md-bold chores__foot", choreSurface, "Chore list earnings");
            choreList.style.display = DisplayStyle.None;
            questMore.style.display = DisplayStyle.None;
            clock = E("clock", top, "Clock");
            var sun = E("clock__sun", clock);
            E("clock__sun-img", sun);
            clockText = T("", "t-h4 clock__time", clock, "Clock text");
            // the HUD's banners speak from the bottom centre
            hudBannerSlot = E("banner-slot", stage, "HUD banners");
            // resting: away (the HUD comes in once the town is up)
            motion.Set(quest, x: -48, y: -12, scale: 0.94f, opacity: 0);
            motion.Set(clock, x: 48, y: -12, scale: 0.94f, opacity: 0);
        }

        void BuildToggle()
        {
            toggleBox = E("phone-toggle", stage, "Phone toggle");
            toggle = AltButton(toggleBox, "Phone", "P", () => { if (open) CloseAll(true); else OpenPhone(null); });
            toggle.root.name = "Phone button";
            Reg("toggle", () => toggle.onClick());
            motion.Set(toggleBox, opacity: 0);
            toggleBox.style.display = DisplayStyle.None;
        }

        /// <summary>Phone ⇄ Close: the label and its key change on themselves, and the button steps from the HUD inset (60, 32) to the
        /// pages' (80, 40).</summary>
        void SetToggle(bool phoneUp)
        {
            SetMorph(toggle.label, phoneUp ? "Close" : "Phone", motion);
            SetMorph(toggle.key, phoneUp ? "ESC" : "P", motion);
            motion.To(toggleBox, SidPhoneMotion.Soft, x: phoneUp ? -20 : 0, y: phoneUp ? -8 : 0);
        }

        void UpdateHud(SidGame g)
        {
            bool started = g && g.Started;
            bool cinematic = SidCamera.CinematicActive;
            var mode = g ? g.Mode : SidGame.GameMode.Menu;
            bool pieces = started && !open && (mode == SidGame.GameMode.Play || mode == SidGame.GameMode.Overview) && !SidTutorial.Active && !cinematic;
            bool button = started && (open || (mode == SidGame.GameMode.Play && !SidTutorial.Active && !cinematic));
            // the phone opening (and the Town Overview) sends the pieces off with the design's motion; anything else taking the
            // screen (photo mode, a window, the pause menu, a scene) takes them at once, so nothing of the HUD lingers over it
            bool snap = started && mode != SidGame.GameMode.Play && mode != SidGame.GameMode.Phone && mode != SidGame.GameMode.Overview;
            if (pieces != hudShown) ShowHudPieces(pieces, snap);
            if (button != toggleShown) ShowToggle(button, snap);
            // inside a shop the card is never on the screen, whatever it would say (the clock stays).  Working a shop's
            // till, what to do next is said by the notices at the top and the prompt at the bottom.
            bool away = started && SidHUD.InLocal;
            if (away != questAway) { questAway = away; quest.EnableInClassList("quest--away", away); if (away) SetChores(false); }
            if (!started) return;

            var s = SidSave.State;
            if (s == null) return;
            // the words change a few times a minute: read them four times a second, not every frame (no garbage per frame)
            if (Time.unscaledTime < hudReadAt) return;
            hudReadAt = Time.unscaledTime + 0.25f;
            string time = s.Clock.ToUpperInvariant();
            if (time != shownClock) { shownClock = time; clockText.text = time; }
            var goal = SidQuests.Current();
            string text = goal.Has ? (string.IsNullOrEmpty(goal.text) ? goal.title : goal.text) : ChoresLine();
            if (text != shownQuest)
            {
                shownQuest = text;
                quest.EnableInClassList("quest--none", text == null);
                questText.text = text ?? "";
            }
            int n = QuestCount(goal);
            if (n != shownQuestCount)
            {
                bool was = shownQuestCount > 0;
                shownQuestCount = n;
                questBadge.style.display = n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                questBadgeText.text = n.ToString();
                if (n > 0 && !was && hudShown) { motion.Set(questBadge, scale: 0); motion.To(questBadge, SidPhoneMotion.Pop, scale: 1); }
                SetAppBadge("quests", n);
            }
            UpdateChores(mode);
        }

        /// <summary>The chores still to do today, under the quest card: one row each, so the list is as long as what is
        /// left and gets shorter as chores are done.  It opens at home, in the street and in Town view (the card is a button
        /// wherever it shows; inside a shop it is put away), and shuts by itself in a shop, when the phone comes up and when
        /// nothing is left.  Each row is a button too: it takes the player home to that chore.</summary>
        void UpdateChores(SidGame.GameMode mode)
        {
            List<ChoreEntry> left = null;
            try { left = SidChores.Today().Where(c => !SidChores.IsDone(c.id)).ToList(); } catch (Exception) { }
            int n = left != null ? left.Count : 0;
            // (in Town view too: the card is on the screen there, so it is a button there)
            bool can = hudShown && !questAway && n > 0 && (mode == SidGame.GameMode.Play || mode == SidGame.GameMode.Overview);
            if (can != choresCan)
            {
                choresCan = can;
                questHit.pickingMode = can ? PickingMode.Position : PickingMode.Ignore;
                questMore.style.display = can ? DisplayStyle.Flex : DisplayStyle.None;
                if (!can) { quest.RemoveFromClassList("quest--hover"); SetChores(false); }
            }
            int earned = 0; try { earned = SidChores.EarnedToday; } catch (Exception) { }
            string signature = n == 0 ? "" : string.Join("|", left.Select(c => c.id)) + "#" + earned;
            if (signature == shownChores) return;
            shownChores = signature;
            choreRows.Clear();
            choreHead.text = "To do today  ·  click one to start";
            choreFoot.text = earned > 0 ? "Earned today: " + earned + " coins" : "Each chore pays coins once a day";
            for (int i = 0; i < n; i++)
            {
                var row = E(i == 0 ? "chore chore--first" : "chore", choreRows, "Chore " + left[i].id);
                // (SH-068: E() makes elements the pointer passes through; a row is a button, so it takes the pointer)
                row.pickingMode = PickingMode.Position;
                var box = E("chore__box", row);
                // (each chore's own colour, the one its card on the board has)
                var tint = new StyleColor(left[i].color);
                box.style.borderTopColor = tint; box.style.borderRightColor = tint; box.style.borderBottomColor = tint; box.style.borderLeftColor = tint;
                T(left[i].title, "t-p-lg-bold chore__title", row);
                T("+" + left[i].coins, "t-p-md-bold chore__coins", row, "Chore coins");
                // a click on a chore takes the player home and starts it (SidChoreBoardSpot.GoToBoard)
                string id = left[i].id;
                row.AddManipulator(new Clickable(() => DoChore(id)));
                row.RegisterCallback<PointerEnterEvent>(_ => { row.AddToClassList("chore--hover"); SidAudio.Hover(); });
                row.RegisterCallback<PointerLeaveEvent>(_ => row.RemoveFromClassList("chore--hover"));
            }
        }

        /// <summary>A chore on the list was clicked: home, up to the chore board, with that chore's card open and ready to start.</summary>
        void DoChore(string id)
        {
            if (!choresCan) return;
            SidAudio.Click();
            if (SidChoreBoardSpot.GoToBoard(id)) SetChores(false);
        }
        /// <summary>Checks: click a row of the open chores list (false: no such row, or the trip home did not start).</summary>
        internal static bool TestClickChore(string id)
        {
            if (!I || !I.choresCan || !I.choresOpen) return false;
            return SidChoreBoardSpot.GoToBoard(id);
        }

        void SetChores(bool on)
        {
            if (on == choresOpen || choreList == null) return;
            choresOpen = on;
            quest.EnableInClassList("quest--open", on);
            if (on)
            {
                choreList.style.display = DisplayStyle.Flex;
                motion.Set(choreList, y: -14, scale: 0.96f, opacity: 0);
                motion.To(choreList, SidPhoneMotion.Reveal, y: 0, scale: 1, opacity: 1);
                motion.To(questMore, SidPhoneMotion.Soft, rotate: 180);
            }
            else
            {
                motion.Tween(choreList, 0.14f, SidPhoneMotion.EaseIn, y: -14, scale: 0.96f, opacity: 0);
                choreList.schedule.Execute(() => { if (!choresOpen) choreList.style.display = DisplayStyle.None; }).StartingIn(160);
                motion.To(questMore, SidPhoneMotion.Soft, rotate: 0);
            }
        }

        /// <summary>No goal in hand: the card points at today's chores while some are left; null (the card steps away) when none are.</summary>
        static string ChoresLine()
        {
            int left = 0;
            try { left = Mathf.Max(0, SidChores.TodayCount - SidChores.DoneCount); } catch (Exception) { }
            return left <= 0 ? null : left == 1 ? "One chore left today: click to see it" : left + " chores left today: click to see them";
        }

        /// <summary>Checks: the quest card is the button to today's chores list right now.</summary>
        internal static bool QuestLinksToChores => I && I.choresCan;
        /// <summary>Checks: what a pointer over the middle of the quest card lands on is the card.</summary>
        internal static bool QuestTakesPointer
        {
            get
            {
                if (!I || I.doc == null || I.quest == null || I.doc.rootVisualElement?.panel == null) return false;
                var picked = I.doc.rootVisualElement.panel.Pick(I.quest.worldBound.center);
                return picked != null && (picked == I.quest || I.quest.Contains(picked));
            }
        }
        /// <summary>Checks: a real press and release on the middle of the quest card, sent through the panel as the mouse's would be
        /// (so the pointer has to find the card, and the click has to reach its handler).</summary>
        internal static bool ChoreRowTakesPointer(string id)
        {
            var row = I && I.choreRows != null ? I.choreRows.Q<VisualElement>("Chore " + id) : null;
            if (row == null || I.doc.rootVisualElement?.panel == null) return false;
            var picked = I.doc.rootVisualElement.panel.Pick(row.worldBound.center);
            return picked != null && (picked == row || row.Contains(picked));
        }
        /// <summary>Checks: a real press and release on a row of the open chores list, through the panel (SH-068).</summary>
        internal static bool TestPressChoreRow(string id)
        {
            var row = I && I.choreRows != null ? I.choreRows.Q<VisualElement>("Chore " + id) : null;
            if (row == null || I.doc.rootVisualElement?.panel == null) return false;
            var root = I.doc.rootVisualElement; Vector2 at = row.worldBound.center;
            var down = new Event { type = EventType.MouseDown, mousePosition = at, button = 0, clickCount = 1 };
            using (var e = PointerDownEvent.GetPooled(down)) root.SendEvent(e);
            var up = new Event { type = EventType.MouseUp, mousePosition = at, button = 0, clickCount = 1 };
            using (var e = PointerUpEvent.GetPooled(up)) root.SendEvent(e);
            return true;
        }
        internal static void TestClickQuest()
        {
            if (!I || I.doc == null || I.quest == null || I.doc.rootVisualElement?.panel == null) return;
            var root = I.doc.rootVisualElement; Vector2 at = I.quest.worldBound.center;
            var down = new Event { type = EventType.MouseDown, mousePosition = at, button = 0, clickCount = 1 };
            using (var e = PointerDownEvent.GetPooled(down)) root.SendEvent(e);
            var up = new Event { type = EventType.MouseUp, mousePosition = at, button = 0, clickCount = 1 };
            using (var e = PointerUpEvent.GetPooled(up)) root.SendEvent(e);
        }

        /// <summary>The red count on the quest card and the Quests app: the goal in hand and today's chores still to do.</summary>
        static int QuestCount(SidQuests.Goal goal)
        {
            int n = goal.Has ? 1 : 0;
            try { n += Mathf.Max(0, SidChores.TodayCount - SidChores.DoneCount); } catch (Exception) { }
            return n;
        }

        /// <summary>Each piece leaves toward its own edge and comes back from it (staggered; reveal spring).</summary>
        void ShowHudPieces(bool on, bool snap = false)
        {
            hudShown = on;
            if (!on) SetChores(false);
            if (!on && snap)
            {
                motion.Set(quest, x: -48, y: -12, scale: 0.94f, opacity: 0);
                motion.Set(clock, x: 48, y: -12, scale: 0.94f, opacity: 0);
                HideBanner(hudBanner);
                return;
            }
            if (on)
            {
                motion.To(quest, SidPhoneMotion.Reveal, x: 0, y: 0, scale: 1, opacity: 1, delay: 0.12f);
                motion.To(clock, SidPhoneMotion.Reveal, x: 0, y: 0, scale: 1, opacity: 1, delay: 0.17f);
            }
            else
            {
                motion.Tween(quest, 0.18f, SidPhoneMotion.EaseIn, x: -48, y: -12, scale: 0.94f, opacity: 0);
                motion.Tween(clock, 0.18f, SidPhoneMotion.EaseIn, x: 48, y: -12, scale: 0.94f, opacity: 0, delay: 0.03f);
                HideBanner(hudBanner);
            }
        }

        void ShowToggle(bool on, bool snap = false)
        {
            toggleShown = on;
            if (!on && snap)
            {
                toggleClosing = true;
                motion.Set(toggleBox, opacity: 0);
                toggleBox.style.display = DisplayStyle.None;
                return;
            }
            if (on)
            {
                toggleClosing = false;
                toggleBox.style.display = DisplayStyle.Flex;
                motion.Tween(toggleBox, 0.2f, SidPhoneMotion.EaseOut, opacity: 1);
            }
            else
            {
                toggleClosing = true;
                motion.Tween(toggleBox, 0.14f, SidPhoneMotion.EaseIn, opacity: 0);
                toggleBox.schedule.Execute(() => { if (toggleClosing) toggleBox.style.display = DisplayStyle.None; }).StartingIn(160);
            }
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
            else art = Pic(picture, tile, "ph-pic banner__art");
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

        /// <summary>Press a named control as a click would ("toggle", "app:wallet", "home", "car:summon", "wallet:send", "page:back",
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

        /// <summary>Where the phone is: "closed", "home", "app:car", "app:wallet", "page:inventory", "page:friends", "add-friends".</summary>
        public static string State => !I || !I.open ? "closed" : I.addfOpen ? "add-friends" : I.page != null ? "page:" + I.page : I.phoneApp != null ? "app:" + I.phoneApp : "home";
        /// <summary>Every animation has come to rest (the checks wait for it before a picture).</summary>
        public static bool Settled => I && !I.motion.IsMoving(I.phone) && !I.PageMoving;
        /// <summary>The text of a named label, for the checks ("Quest text", "Clock text", "Wallet amount"...).</summary>
        public static string TextOf(string name) => I && I.stage != null ? I.stage.Q<Label>(name)?.text : null;
        /// <summary>A named element (panel pixels are the design's 1920 x 1080), for the checks.</summary>
        public static VisualElement Element(string name) => I && I.stage != null ? I.stage.Q(name) : null;
        /// <summary>The panel's root, for the checks' pictures of where things sit.</summary>
        public static VisualElement Stage => I ? I.stage : null;
        /// <summary>Whether the HUD pieces are showing, and the Phone button.</summary>
        public static bool HudShowing => I && I.hudShown;
        /// <summary>How many pieces are animating (0 when everything is at rest).</summary>
        public static int Animating => I ? I.motion.Moving : 0;
        public static bool ButtonShowing => I && I.toggleShown;
    }
}
