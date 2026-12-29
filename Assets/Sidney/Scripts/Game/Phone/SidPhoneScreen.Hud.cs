using System;
using UnityEngine;
using UnityEngine.UIElements;
using static SidneyHarbor.Game.SidPhoneKit;

namespace SidneyHarbor.Game
{
    /// <summary>The HUD (SH-073, Day's design; src/screens/Hud.tsx): the Menu and Quest tiles (top left), the clock (top right) and the
    /// Phone tile (bottom right).  The Quest tile unrolls what to do next while the pointer is on it and opens the Quests window; its
    /// count is what is left to do or to claim.  The Town View tile (SidHudView) and the minimap stay on the uGUI HUD (SidHUD) and
    /// move with these pieces.  In Town view, and while the phone or the Quests window is up, every piece is away; then the
    /// bottom-right corner may hold "Close ESC".</summary>
    public sealed partial class SidPhoneScreen
    {
        VisualElement hud, clock, quest, questPill, questCopy;
        HudTile menuTile, questTile, phoneTile;
        Label questKind, questText, clockText;
        VisualElement cornerBox; Alt corner;
        VisualElement hudBannerSlot, hudBanner;
        bool hudShown, questAway, questOver, questNew, cornerShown;
        const float NewQuestSeconds = 6, QuestWords = 250;
        float hudReadAt, questNewUntil; string shownQuest = "\u0001", shownClock;
        (VisualElement e, float x, float y, float delay)[] hudPieces;

        /// <summary>The Phone tile's name in the panel (the tutorial keeps it in view on the slide about it).</summary>
        public const string PhoneTileName = "Phone button";
        /// <summary>The Quest tile's name in the panel (likewise).</summary>
        public const string QuestTileName = "Quest";

        /// <summary>Where a named piece of the HUD is on the screen, in screen pixels (y up), or null while the HUD is
        /// away or the piece is not drawn.  The tutorial draws its ring round the Phone button with it.</summary>
        internal static Rect? OnScreen(string name)
        {
            var e = Element(name);
            if (e?.panel == null || !I.hudShown || e.resolvedStyle.display == DisplayStyle.None || e.resolvedStyle.opacity < .5f) return null;
            var panel = e.panel.visualTree.worldBound; var b = e.worldBound;
            if (panel.width < 1 || panel.height < 1 || b.width < 1 || b.height < 1) return null;
            float kx = Screen.width / panel.width, ky = Screen.height / panel.height;
            return Rect.MinMaxRect(b.xMin * kx, Screen.height - b.yMax * ky, b.xMax * kx, Screen.height - b.yMin * ky);
        }

        /// <summary>The Quest tile is put away (inside a shop, SH-053).</summary>
        public static bool QuestAway => I && I.questAway;

        void BuildHud()
        {
            hud = E("hud", stage, "HUD");
            menuTile = HudButton(hud, "navy", "Menu", false, OpenMenu);
            menuTile.root.name = "Menu button";
            menuTile.root.AddToClassList("hudbtn--menu");
            Pic("hud-menu", menuTile.face, "hudbtn__menu-pic");
            Reg("menu", OpenMenu);

            questTile = HudButton(hud, "blue", null, false, ClickQuest);
            quest = questTile.root;
            quest.name = QuestTileName;
            quest.AddToClassList("hudbtn--quest");
            var crop = E("quest__icon", questTile.face);
            E("quest__icon-pic", crop);
            // what to do next, rolled up behind the tile until the pointer is on it
            questPill = E("quest__pill", null, "Quest pill");
            quest.Insert(0, questPill);
            var surface = E("quest__surface", questPill);
            questCopy = E("quest__copy", surface);
            questKind = T("", "quest__label", questCopy, "Quest kind");
            questText = T("", "t-p-md-bold quest__text", questCopy, "Quest text");
            questPill.pickingMode = PickingMode.Position;
            questPill.AddManipulator(new Clickable(() => { SidAudio.Click(); ClickQuest(); }));
            quest.RegisterCallback<PointerEnterEvent>(_ => { questOver = true; FitQuest(); });
            quest.RegisterCallback<PointerLeaveEvent>(_ => { questOver = false; FitQuest(); });
            questCopy.RegisterCallback<GeometryChangedEvent>(_ => FitQuest());
            Reg("quest", ClickQuest);

            clock = E("clock", hud, "Clock");
            var sun = E("clock__sun", clock);
            E("clock__sun-img", sun);
            clockText = T("", "t-h5 clock__time", clock, "Clock text");

            phoneTile = HudButton(hud, "teal", "Phone", true, () => OpenPhone(null));
            phoneTile.root.name = PhoneTileName;
            phoneTile.root.AddToClassList("hudbtn--phone");
            Pic("hud-phone", phoneTile.face, "hudbtn__phone-pic");
            Reg("toggle", () => { if (open) CloseAll(true); else OpenPhone(null); });

            hudPieces = new[] { (menuTile.root, -48f, -12f, 0.12f), (quest, -48f, -12f, 0.12f), (clock, 48f, -12f, 0.17f), (phoneTile.root, 48f, 16f, 0.27f) };
            // resting: away (the HUD comes in once the town is up)
            foreach (var (e, x, y, _) in hudPieces) motion.Set(e, x: x, y: y, scale: 0.94f, opacity: 0);
            hud.style.display = DisplayStyle.None;
            // the HUD's banners speak from the bottom centre
            hudBannerSlot = E("banner-slot", stage, "HUD banners");
        }

        /// <summary>The bottom-right "Close ESC": while the Quests window or an app inside the phone is up (pages have their own).</summary>
        void BuildCorner()
        {
            cornerBox = E("corner-action", stage, "Corner action");
            corner = AltButton(cornerBox, "Close", () => CloseAll(true));
            corner.root.name = "Button Corner Close";
            Reg("corner", () => { if (cornerShown) CloseAll(true); });
            motion.Set(cornerBox, y: 28, scale: 0.9f, opacity: 0);
            cornerBox.style.display = DisplayStyle.None;
        }

        void OpenMenu()
        {
            if (!hudShown || !SidGame.I || !SidGame.I.CanUseGameplayInput) return;
            SidMenu.ShowPause();
        }
        void ClickQuest() { if (hudShown && !questAway) OpenPhone("quests"); }

        /// <summary>The pill's width: the tile's own tail while rolled up, the words' while the pointer is on it, and for a moment when
        /// there is something new to do (then without its kind, and with the count on the pill's far corner).</summary>
        void FitQuest()
        {
            bool words = hudShown && !questAway && !string.IsNullOrEmpty(shownQuest) && shownQuest != "\u0001";
            bool over = questOver && words, fresh = questNew && words && !over, on = over || fresh;
            quest.EnableInClassList("quest--over", over);
            quest.EnableInClassList("quest--open", on);
            quest.EnableInClassList("quest--new", fresh);
            if (on) SizeQuest();
            float width = questCopy.layout.width;
            float pill = on && width > 1 ? Mathf.Ceil(width) + 4 : 46;
            questPill.style.width = pill;
            questTile.badge.style.right = fresh ? 41 - pill : -12;         // (9 px past the pill's end, which starts 32 px into the tile)
            questTile.badge.style.top = fresh ? -8 : -12;
        }
        /// <summary>The words take two lines in the design's 380 px pill; a longer goal widens it until it fits.</summary>
        void SizeQuest()
        {
            if (questText.panel == null || sizedQuest == questText.text) return;
            float w = QuestWords;
            for (; w < 560; w += 20)
                if (questText.MeasureTextSize(questText.text, w, VisualElement.MeasureMode.Exactly, 0, VisualElement.MeasureMode.Undefined).y <= 42) break;
            questText.style.width = w;
            sizedQuest = questText.text;
        }
        string sizedQuest;

        void UpdateHud(SidGame g)
        {
            bool started = g && g.Started;
            var mode = g ? g.Mode : SidGame.GameMode.Menu;
            // (the tutorial's slides show the town without the HUD, but for the one that points out the Phone button: SidSlideTour.ShowsHud)
            bool pieces = started && !open && (mode == SidGame.GameMode.Play || SidPauseBlur.Holding) && !SidTutorial.Active && (!SidSlideTour.Busy || SidSlideTour.ShowsHud) && !SidCamera.CinematicActive && !SidTheater.Watching;
            // the phone opening (and Town view) sends the pieces off with the design's motion; anything else taking the
            // screen (photo mode, a window, the pause menu, a scene) takes them at once, so nothing of the HUD lingers over it
            bool snap = started && mode != SidGame.GameMode.Play && mode != SidGame.GameMode.Phone && mode != SidGame.GameMode.Overview;
            if (pieces != hudShown) ShowHudPieces(pieces, snap);
            bool close = open && !suspended && page == null && (questsUp || phoneApp != null);
            if (close != cornerShown) ShowCorner(close);
            // inside a shop the Quest tile is never on the screen, whatever it would say (Menu, the clock and Phone stay)
            bool away = started && SidHUD.InLocal;
            if (away != questAway) { questAway = away; quest.EnableInClassList("quest--away", away); questOver = false; FitQuest(); }
            if (!started) return;

            var s = SidSave.State;
            if (s == null) return;
            // the words change a few times a minute: read them four times a second, not every frame (no garbage per frame)
            if (Time.unscaledTime < hudReadAt) return;
            hudReadAt = Time.unscaledTime + 0.25f;
            string time = s.Clock.ToUpperInvariant();
            if (time != shownClock) { shownClock = time; clockText.text = time; }
            var (kind, title) = NextQuest(out int left);
            string words = title == null ? "" : kind + "\n" + title;
            if (questNew && Time.unscaledTime > questNewUntil) { questNew = false; FitQuest(); }
            if (words != shownQuest)
            {
                // (not for the first words of a session, nor while the HUD is away)
                if (hudShown && shownQuest != "\u0001" && words != "") { questNew = true; questNewUntil = Time.unscaledTime + NewQuestSeconds; }
                shownQuest = words;
                questKind.text = kind ?? "";
                questText.text = title ?? "";
                FitQuest();
            }
            questTile.SetBadge(left, motion, hudShown);
            phoneTile.SetBadge(RequestCount, motion, hudShown);
        }

        /// <summary>What the Quest tile names: the story's goal in hand, else the picked (or first unfinished) task; and how many
        /// tasks are left to do or to claim.</summary>
        static (string kind, string title) NextQuest(out int left)
        {
            left = 0;
            try
            {
                var goal = SidQuests.Current();
                int ready = SidTasks.ReadyCount;
                left = (goal.Has ? 1 : 0) + SidTasks.OpenCount + ready;
                if (goal.Has) return ("Story Quest:", string.IsNullOrEmpty(goal.text) ? goal.title : goal.text);
                var task = SidTasks.Tracked(out bool home);
                if (task != null) return (home ? "Home Quest:" : "Town Quest:", task.title);
                return ("Quests:", ready > 0 ? "Claim your rewards" : "All done for today");
            }
            catch (Exception) { return ("Quests:", "See today’s tasks"); }
        }

        /// <summary>Each piece leaves toward its own edge and comes back from it (staggered; reveal spring).</summary>
        void ShowHudPieces(bool on, bool snap = false)
        {
            hudShown = on;
            questOver = questNew = false; FitQuest();
            if (!on) HideBanner(hudBanner);
            if (on)
            {
                hud.style.display = DisplayStyle.Flex;
                foreach (var (e, _, _, delay) in hudPieces) motion.To(e, SidPhoneMotion.Reveal, x: 0, y: 0, scale: 1, opacity: 1, delay: delay);
                return;
            }
            if (snap)
            {
                foreach (var (e, x, y, _) in hudPieces) motion.Set(e, x: x, y: y, scale: 0.94f, opacity: 0);
                hud.style.display = DisplayStyle.None;
                return;
            }
            for (int i = 0; i < hudPieces.Length; i++)
                motion.Tween(hudPieces[i].e, 0.18f, SidPhoneMotion.EaseIn, x: hudPieces[i].x, y: hudPieces[i].y, scale: 0.94f, opacity: 0, delay: i * 0.02f);
            hud.schedule.Execute(() => { if (!hudShown) hud.style.display = DisplayStyle.None; }).StartingIn(300);
        }

        void ShowCorner(bool on)
        {
            cornerShown = on;
            if (on)
            {
                cornerBox.style.display = DisplayStyle.Flex;
                motion.Set(cornerBox, y: 28, scale: 0.9f, opacity: 0);
                motion.To(cornerBox, SidPhoneMotion.Pop, y: 0, scale: 1, opacity: 1, delay: 0.2f);
                return;
            }
            motion.Tween(cornerBox, 0.14f, SidPhoneMotion.EaseIn, y: 16, scale: 0.94f, opacity: 0);
            cornerBox.schedule.Execute(() => { if (!cornerShown) cornerBox.style.display = DisplayStyle.None; }).StartingIn(180);
        }

        // ------------------------------------------------------------ the automated checks
        /// <summary>What a pointer over the middle of the named element lands on is that element (or something inside it).</summary>
        internal static bool TakesPointer(string name)
        {
            var e = Element(name);
            if (e?.panel == null) return false;
            var picked = e.panel.Pick(e.worldBound.center);
            return picked != null && (picked == e || e.Contains(picked));
        }
        /// <summary>A real press and release on the middle of the named element, sent through the panel as the mouse's would be (so the
        /// pointer has to find it, and the click has to reach its handler).</summary>
        internal static bool TestClick(string name)
        {
            var e = Element(name);
            if (e?.panel == null) return false;
            var root = I.doc.rootVisualElement; Vector2 at = e.worldBound.center;
            var down = new Event { type = EventType.MouseDown, mousePosition = at, button = 0, clickCount = 1 };
            using (var ev = PointerDownEvent.GetPooled(down)) root.SendEvent(ev);
            var up = new Event { type = EventType.MouseUp, mousePosition = at, button = 0, clickCount = 1 };
            using (var ev = PointerUpEvent.GetPooled(up)) root.SendEvent(ev);
            return true;
        }
        /// <summary>Unroll the Quest tile, as the pointer on it does (for a picture).</summary>
        internal static void TestHoverQuest(bool on) { if (I) { I.questOver = on; I.FitQuest(); } }
        /// <summary>Unroll the Quest tile as something new to do does (for a picture).</summary>
        internal static void TestNewQuest(bool on) { if (I) { I.questNew = on; I.questNewUntil = Time.unscaledTime + 60; I.FitQuest(); } }
    }
}
