using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using static SidneyHarbor.Game.SidPhoneKit;

namespace SidneyHarbor.Game
{
    /// <summary>The Quests window (SH-073; src/screens/Quests.tsx and components/TabBar.tsx): a card over the blurred town with two lists,
    /// <b>Home Tasks</b> (today's chores) and <b>Town Tasks</b> (SidTasks).  Q and E, or the tabs, change list; Esc, the X, the corner button
    /// or a click beside the card close it.  Each row's one button follows its task: Go, Claim, Claimed.  It is part of the phone's
    /// session (GameMode.Phone, <c>SidPhone.Open("quests")</c>) with the phone itself put away.</summary>
    public sealed partial class SidPhoneScreen
    {
        static readonly (string id, string label)[] QuestTabs = { ("home", "Home Tasks"), ("town", "Town Tasks") };

        VisualElement questsLayer, questsCard, questsPane, questsBar, questsPill, qList, qRows, qBonus;
        readonly List<(string id, VisualElement tab, Label count)> qTabs = new List<(string, VisualElement, Label)>();
        VisualElement capQ, capE;
        Label qReset, qNote, qBonusCount, qBonusText;
        Btn qBonusButton;
        bool questsUp; string questTab = "home", questsSignature;
        float questsReadAt, qScroll;

        /// <summary>The Quests window is up; its rows; the list it shows ("home" / "town").</summary>
        public static bool QuestsOpen => I && I.questsUp;
        public static int QuestRows => I && I.qRows != null ? I.qRows.childCount : 0;
        public static string QuestList => I ? I.questTab : null;

        void BuildQuests()
        {
            questsLayer = E("quests-layer", stage, "Quests layer");
            var dim = E("quests-dim", questsLayer, "Quests dim");
            dim.pickingMode = PickingMode.Position;
            dim.RegisterCallback<ClickEvent>(_ => { if (questsUp) CloseAll(true); });
            questsCard = E("quests", questsLayer, "Quests");
            questsCard.pickingMode = PickingMode.Position;
            var clip = E("quests__clip", questsCard);

            var head = E("quests__head", clip);
            Dots("blue", head);
            T("Quests", "t-h3 quests__title", head);
            var close = IconButton(head, "secondary", "lg", "close", () => CloseAll(true));
            close.root.name = "Button Close Quests";
            Reg("quests:close", close.Press);

            var body = E("quests__body", clip);
            questsBar = E("quests__bar", body);
            capQ = Cap("Q", questsBar, () => StepQuestTab(-1));
            var tabs = E("qtabs", questsBar, "Quests tabs");
            questsPill = E("qtabs__pill", tabs);
            E("qtabs__pill-face", questsPill);
            foreach (var (id, label) in QuestTabs)
            {
                var tab = E("qtab" + (qTabs.Count > 0 ? " gap" : ""), tabs, "quest-tab-" + id);
                var content = E("qtab__content", tab);
                T(label, "t-h6-alt qtab__label", content);
                var chip = E("qtab__chip", content);
                var count = T("0", "t-p-md-bold", chip, "Quest count " + id);
                string key = id;
                Pressable(tab, () => ShowQuestTab(key, 0));
                Reg("quests:tab:" + id, () => ShowQuestTab(key, 0));
                qTabs.Add((id, tab, count));
            }
            tabs.RegisterCallback<GeometryChangedEvent>(_ => MoveQuestPill(false));
            capE = Cap("E", questsBar, () => StepQuestTab(1));
            E("quests__spacer", questsBar);
            var reset = E("qreset", questsBar);
            Icon("clock", reset, "ph-icon--16");
            qReset = T("", "t-p-md-bold", reset, "Quests reset");

            questsPane = E("qpane", body);
            qBonus = E("qbonus", questsPane, "Quests bonus");
            var box = E("qbonus__count", qBonus);
            qBonusCount = T("", "qbonus__count-text", box, "Quests bonus count");
            Coin(qBonus, 38);
            qBonusText = T("", "t-p-lg-bold qbonus__text", qBonus, "Quests bonus text");
            qBonusButton = Button(qBonus, "primary", "large", "Claim Bonus", "gift", null, ClaimQuestBonus);
            qBonusButton.root.name = "Button Claim Bonus";
            Reg("quests:bonus", qBonusButton.Press);
            // the list scrolls with the wheel (no ScrollView: the card is scaled as it pops in, which a ScrollView inside does not take)
            qList = E("qlist", questsPane, "Quests list");
            qList.pickingMode = PickingMode.Position;
            qRows = E("qlist__rows", qList, "Quests rows");
            qRows.usageHints |= UsageHints.DynamicTransform;
            qList.RegisterCallback<WheelEvent>(e => { ScrollQuests(qScroll + e.delta.y * 24); e.StopPropagation(); });

            var foot = E("quests__foot", body);
            qNote = T("", "t-p-lg quests__note", foot, "Quests note");
            E("quests__spacer", foot);
            SmallCap("E", foot); SmallCap("Q", foot);
            T("Switch Tab", "t-p-lg-bold quests__switch", foot);

            motion.Set(questsLayer, opacity: 0);
            motion.Set(questsCard, y: 40, scale: 0.92f, opacity: 0);
            questsLayer.style.display = DisplayStyle.None;
        }

        VisualElement Cap(string key, VisualElement parent, Action act)
        {
            var c = E("keycap", parent, "Quests key " + key);
            T(key, "t-p-lg-bold", c);
            Pressable(c, act);
            return c;
        }
        static void SmallCap(string key, VisualElement parent) => T(key, "t-p-md-bold", E("keycap keycap--sm", parent));
        static VisualElement Coin(VisualElement parent, float size)
        {
            var c = E("ph-coin", parent);
            c.style.width = size; c.style.height = size;
            E("ph-coin__pic", c);
            return c;
        }

        // ------------------------------------------------------------ up and away
        void ShowQuests(bool on)
        {
            if (on == questsUp) return;
            questsUp = on;
            if (on)
            {
                questsLayer.style.display = DisplayStyle.Flex;
                questsSignature = null; questsReadAt = 0;
                // where there is something to claim, else where there is something left to do
                bool homeLeft = SidTasks.HomeRows().Any(r => r.stage == SidTasks.Stage.Open);
                questTab = SidTasks.ReadyCount > 0 || !homeLeft ? "town" : "home";
                FillQuests(true, 0.2f);
                MoveQuestPill(false);
                motion.Tween(questsLayer, 0.2f, SidPhoneMotion.EaseOut, opacity: 1);
                motion.Set(questsCard, y: 40, scale: 0.92f, opacity: 0);
                motion.To(questsCard, SidPhoneMotion.Pop, y: 0, scale: 1, opacity: 1);
                motion.Set(questsPane, x: 0, opacity: 1);
                SidPauseBlur.Begin();
                SidAudio.Play("ui_open", 0.4f, true);
                return;
            }
            SidPauseBlur.End();
            motion.Tween(questsLayer, 0.16f, SidPhoneMotion.EaseIn, opacity: 0);
            motion.Tween(questsCard, 0.16f, SidPhoneMotion.EaseIn, y: 40, scale: 0.92f, opacity: 0);
            questsLayer.schedule.Execute(() => { if (!questsUp) questsLayer.style.display = DisplayStyle.None; }).StartingIn(200);
        }

        void StepQuestTab(int way)
        {
            int i = Array.FindIndex(QuestTabs, t => t.id == questTab);
            ShowQuestTab(QuestTabs[(i + way + QuestTabs.Length) % QuestTabs.Length].id, way);
        }
        void ShowQuestTab(string id, int way)
        {
            if (!questsUp || id == questTab) return;
            if (way == 0) way = Array.FindIndex(QuestTabs, t => t.id == id) > Array.FindIndex(QuestTabs, t => t.id == questTab) ? 1 : -1;
            questTab = id;
            MoveQuestPill(true);
            FillQuests(true, 0.02f);
            motion.Set(questsPane, x: way * 32, opacity: 0);
            motion.To(questsPane, SidPhoneMotion.Reveal, x: 0, opacity: 1);
        }

        void MoveQuestPill(bool animate)
        {
            foreach (var (id, tab, _) in qTabs)
            {
                bool on = id == questTab;
                tab.EnableInClassList("is-selected", on);
                if (!on) continue;
                var r = tab.layout;
                if (float.IsNaN(r.width) || r.width <= 0) continue;
                float seconds = animate && !SidPhoneMotion.Reduce ? 0.36f : 0;
                questsPill.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("translate"), new StylePropertyName("width") };
                questsPill.style.transitionDuration = new List<TimeValue> { new TimeValue(seconds), new TimeValue(seconds) };
                questsPill.style.transitionTimingFunction = new List<EasingFunction> { new EasingFunction(EasingMode.EaseOutCubic), new EasingFunction(EasingMode.EaseOutCubic) };
                questsPill.style.translate = new Translate(r.x, 0);
                questsPill.style.width = r.width;
            }
        }

        // ------------------------------------------------------------ the list
        void FillQuests(bool enter, float delay = 0)
        {
            bool home = questTab == "home";
            List<SidTasks.Row> homeRows = SidTasks.HomeRows(), townRows = SidTasks.TownRows(), rows = home ? homeRows : townRows;
            string signature = questTab + "|" + SidTasks.BonusClaimed + "|" + homeRows.Count + "|" + string.Join("|", rows.Select(r => r.id + ":" + r.progress + ":" + r.stage + ":" + r.coins));
            qReset.text = SidTasks.ResetText;
            if (!enter && signature == questsSignature) return;
            questsSignature = signature;
            foreach (var (id, _, count) in qTabs) count.text = (id == "home" ? homeRows.Count : townRows.Count).ToString();

            int total = home ? homeRows.Count : SidTasks.Town.Length;
            int done = home ? homeRows.Count(r => r.stage != SidTasks.Stage.Open) : SidTasks.TownDone;
            bool all = total > 0 && done >= total;
            qBonusCount.text = done + "/" + total;
            qBonusText.text = "Complete your " + (home ? "Home" : "Town") + " Tasks to get " + (home ? SidChores.AllDoneBonus : SidTasks.TownBonus) + " coins";
            // (the chores' bonus is paid with the last chore, like the chores themselves)
            bool taken = home ? all : SidTasks.BonusClaimed;
            qBonusButton.Text = taken ? "Claimed" : "Claim Bonus";
            qBonusButton.Enabled = !home && SidTasks.BonusReady;
            qNote.text = home ? "Home Tasks pay as soon as you finish them" : "Rewards you haven’t claimed stay here after the reset";

            foreach (var k in controls.Keys.Where(k => k.StartsWith("quests:act:", StringComparison.Ordinal)).ToList()) controls.Remove(k);
            motion.ForgetTree(qRows);
            qRows.Clear();
            if (enter) qScroll = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                var row = QuestRow(rows[i], home, i > 0);
                if (!enter) continue;
                motion.Set(row, y: 14, opacity: 0);
                motion.To(row, SidPhoneMotion.Reveal, y: 0, opacity: 1, delay: delay + 0.04f + i * 0.045f);
            }
            qRows.style.height = rows.Count * 93;
            ScrollQuests(qScroll);
        }

        VisualElement QuestRow(SidTasks.Row r, bool home, bool rule)
        {
            var row = E("qrow", qRows, "Quest row " + r.id);
            row.pickingMode = PickingMode.Position;
            if (rule) E("qrow__rule", row);
            if (r.icon != null) Pic(r.icon, row, "qrow__icon");
            else
            {
                // a chore: its own picture on its own colour (as on the board)
                var icon = E("qrow__icon qrow__icon--chore", row);
                icon.style.backgroundColor = Color.Lerp(r.color, Color.white, 0.45f);
                var pic = E("qrow__emoji", icon);
                var sprite = ChoreArt.Emoji(r.emoji);
                if (sprite) pic.style.backgroundImage = new StyleBackground(sprite);
            }
            T(r.title, "t-p-lg-bold qrow__title", row);
            T(r.progress + "/" + r.goal, "t-p-md-bold qrow__count", row);
            var bar = E("qbar", row);
            var fill = E("qbar__fill" + (r.stage != SidTasks.Stage.Open ? " qbar__fill--done" : ""), bar);
            fill.style.width = Length.Percent(100f * r.progress / Mathf.Max(1, r.goal));
            var reward = E("qrow__reward", row, "Quest reward " + r.id);
            Coin(reward, 24);
            T(r.coins.ToString("N0"), "t-p-lg-bold qrow__coins", reward);
            Btn b;
            string id = r.id;
            switch (r.stage)
            {
                case SidTasks.Stage.Claimed: b = Button(row, "secondary", "medium", "Claimed", null, null, null, "qrow__btn"); b.Enabled = false; break;
                case SidTasks.Stage.Ready: b = Button(row, "primary", "medium", "Claim", null, null, () => ClaimQuest(id), "qrow__btn"); break;
                default: b = Button(row, "secondary", "medium", "Go", null, "arrow-right", () => GoQuest(id, home), "qrow__btn"); break;
            }
            b.root.name = "Quest button " + id;
            Reg("quests:act:" + id, b.Press);
            return row;
        }

        void ScrollQuests(float to)
        {
            float view = qList.layout.height - 2, content = qRows.childCount * 93;
            qScroll = float.IsNaN(view) || view <= 0 ? 0 : Mathf.Clamp(to, 0, Mathf.Max(0, content - view));
            qRows.style.translate = new Translate(0, -qScroll);
        }

        // ------------------------------------------------------------ what the buttons do
        void ClaimQuest(string id)
        {
            if (!questsUp) return;
            Vector2? at = CoinAt(Element("Quest reward " + id), 12);
            if (SidTasks.Claim(id) <= 0) return;
            SidAudio.Play("coin", 0.7f);
            FillQuests(false);
            Burst(at);
        }
        void ClaimQuestBonus()
        {
            if (!questsUp || questTab != "town" || SidTasks.ClaimBonus() <= 0) return;
            SidAudio.Play("coin", 0.8f);
            Burst(CoinAt(qBonusButton.root, qBonusButton.root.layout.width / 2));
            FillQuests(false);
        }

        /// <summary>Go: off to where the task is done.  A chore: home, up to the board, and that chore starts; the bank and the arcade:
        /// the way there on the street map; the car's two tasks: Call My Car; the job: the Jobs page.</summary>
        void GoQuest(string id, bool home)
        {
            if (!questsUp) return;
            if (SidSave.State != null) SidSave.State.questTracked = id;
            if (home) { CloseAll(true); SidChoreBoardSpot.GoToBoard(id); return; }
            switch (id)
            {
                case SidTasks.Bank: Guide("bank", "Harbour Bank"); break;
                case SidTasks.Arcade: Guide("arcade", "The arcade"); break;
                case SidTasks.Drive when SidVehicle.Driving:
                    CloseAll(true);
                    SidHUD.I?.Toast("You’re at the wheel: every block you drive counts.", SidUI.Sea, 3.5f);
                    break;
                case SidTasks.Drive: case SidTasks.Summon: OpenPhone("car"); break;
                case SidTasks.Job: CloseAll(true); SidPhone.Open("jobs"); break;
            }
        }
        void Guide(string storeId, string name)
        {
            var store = SidStore.Get(storeId);
            CloseAll(true);
            if (!store) return;
            SidRoute.Start(store.DoorPosition, name);
            SidHUD.I?.Toast(name + " is marked on your map: follow the line.", SidUI.Sea, 4);
        }

        Vector2? CoinAt(VisualElement e, float x)
        {
            if (e == null || e.panel == null) return null;
            return questsCard.WorldToLocal(new Vector2(e.worldBound.xMin + x, e.worldBound.center.y));
        }
        static readonly Vector2[] Fan = { new Vector2(-38, -34), new Vector2(-20, -50), new Vector2(-2, -56), new Vector2(18, -48), new Vector2(36, -30), new Vector2(8, -28) };
        /// <summary>A handful of coins thrown up from a reward as it is claimed.</summary>
        void Burst(Vector2? from)
        {
            if (from == null || SidPhoneMotion.Reduce) return;
            for (int i = 0; i < Fan.Length; i++)
            {
                var c = Coin(questsCard, 22);
                c.AddToClassList("ph-coin--burst");
                c.style.left = from.Value.x - 11; c.style.top = from.Value.y - 11;
                float delay = i * 0.035f; var to = Fan[i];
                motion.Set(c, x: 0, y: 0, scale: 0.4f, opacity: 0);
                motion.Tween(c, 0.3f, SidPhoneMotion.EaseOut, x: to.x * 0.8f, y: to.y, scale: 1, opacity: 1, delay: delay);
                c.schedule.Execute(() => motion.Tween(c, 0.4f, SidPhoneMotion.EaseIn, x: to.x, y: to.y + 30, scale: 0.85f, opacity: 0)).StartingIn((long)((delay + 0.32f) * 1000));
                c.schedule.Execute(() => { motion.Forget(c); c.RemoveFromHierarchy(); }).StartingIn((long)((delay + 0.8f) * 1000));
            }
        }

        // ------------------------------------------------------------ every frame
        void UpdateQuests(SidGame g)
        {
            if (!questsUp) return;
            if (!suspended && g && g.Mode == SidGame.GameMode.Phone)
            {
                if (Input.GetKeyDown(KeyCode.Q)) { StepQuestTab(-1); Dip(capQ); }
                else if (Input.GetKeyDown(KeyCode.E)) { StepQuestTab(1); Dip(capE); }
            }
            if (Time.unscaledTime < questsReadAt) return;
            questsReadAt = Time.unscaledTime + 0.5f;
            FillQuests(false);
        }
        static void Dip(VisualElement cap)
        {
            cap.AddToClassList("keycap--down");
            cap.schedule.Execute(() => cap.RemoveFromClassList("keycap--down")).StartingIn(140);
        }
    }
}
