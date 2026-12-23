using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using static SidneyHarbor.Game.SidPhoneKit;

namespace SidneyHarbor.Game
{
    /// <summary>The phone itself (src/screens/Phone.tsx and PhoneApps.tsx): the body that rises from below the screen, its status bar,
    /// the home screen apps, its one button (Close Phone / Back), the two cards beside it, and the two apps that open inside it
    /// (Call My Car, Wallet).</summary>
    public sealed partial class SidPhoneScreen
    {
        // the apps, in Figma order (SH-073: Quests has its own HUD button, Add Friends is on the Friends page)
        static readonly (string id, string label, string color)[] Apps =
        {
            ("store", "Store", "yellow"), ("inventory", "Inventory", "green"), ("call-my-car", "Call My Car", "blue"),
            ("friends", "Friends", "mint"), ("wallet", "Wallet", "green"), ("my-house", "My House", "yellow"),
            ("my-profile", "My Profile", "blue"), ("help", "Help", "mint"),
        };

        VisualElement phoneDim, phoneAnchor, phone, phoneStatus, phoneView, apps, homeWrap, phoneBannerSlot, appScreen;
        readonly List<VisualElement> appSlots = new List<VisualElement>(), appWobbles = new List<VisualElement>();
        readonly Dictionary<string, (VisualElement badge, Label count)> appBadges = new Dictionary<string, (VisualElement, Label)>();
        readonly Dictionary<string, int> appBadgeShown = new Dictionary<string, int>();
        float phoneHideAt = -1;
        bool phoneUp;                    // (the session can be open for the Quests window with the phone away)
        VisualElement navHome, navBack; bool navInApp;
        VisualElement tipWelcome, tipKey; bool tipsShown, welcomeShown, welcomeSeen;

        void BuildPhone()
        {
            phoneDim = E("phone-dim", stage, "Phone dim");
            phoneAnchor = E("phone-anchor", stage, "Phone anchor");
            phone = E("phone", phoneAnchor, "Phone");
            var screen = E("phone__screen", phone);
            var content = E("phone__content", screen);
            phoneStatus = E("phone__status", content);
            T("Sidney H", "t-p-lg-bold phone__carrier", phoneStatus);
            E("phone__notch", phoneStatus);
            var icons = E("phone__status-icons", phoneStatus);
            Icon("cellular-signal-3", icons);
            Icon("battery-full", icons);
            Icon("star", icons, "last");
            phoneView = E("phone__view", content);
            apps = E("phone__apps", phoneView, "Apps");
            for (int i = 0; i < Apps.Length; i++) BuildApp(i);
            homeWrap = E("phone__home", screen);
            // one button under the screen: "Close Phone" on the apps, "Back" inside one; the words change on the button
            var nav = Button(homeWrap, "secondary", "large", "Close Phone", null, null, TapNav);
            nav.root.name = "Phone nav button";
            nav.root.AddToClassList("phone-close");                     // (SidSlideTour puts it away)
            navHome = nav.label; navHome.AddToClassList("phone__nav-text");
            navBack = E("phone__nav-back", nav.face, "Phone nav back");
            Icon("arrow-left", navBack, "ph-icon--20");
            T("Back", "btn__label", navBack);
            motion.Set(navBack, y: 14, opacity: 0);
            Reg("home", nav.Press);
            var side = E("phone__side-buttons", screen);
            E("phone__side-button", side); E("phone__side-button", side);
            BuildTips();
            phoneBannerSlot = E("banner-slot banner-slot--top", stage, "Phone banners");

            // resting: below the screen, put away
            motion.Set(phoneDim, opacity: 0);
            motion.Set(phone, y: 1120, scale: 0.88f, rotate: 4);
            phoneAnchor.style.display = DisplayStyle.None;
            phoneDim.style.display = DisplayStyle.None;
        }

        void BuildApp(int i)
        {
            var (id, label, color) = Apps[i];
            var slot = E("app-slot", apps, "App " + id);
            slot.style.left = (i % 3) * 155.5f;
            slot.style.top = (i / 3) * 184;
            var app = E("app app--" + color, slot);
            var wobble = E("app__wobble", app);
            var icon = E("app__icon", wobble);
            Dots("ink", icon);
            var art = E("app__art", icon);
            switch (id)
            {
                case "store": Pic("store", art, "ph-pic app__art-pic"); break;
                case "inventory": Pic("backpack", art, "ph-pic ph-pic--contain app__art-pic"); break;
                case "wallet": Pic("wallet", art, "ph-pic app__art-pic"); break;
                case "friends": Crop(Pic("friends", art, "ph-pic ph-pic--fill app__art-pic"), -6.7f, -11.16f, 113.46f, 113.46f); break;
                case "call-my-car": Pic("car", art, "ph-pic app__art-pic"); break;
                case "my-house": Pic("my-house", art, "ph-pic ph-pic--fill app__art-pic app__art-pic--house"); break;
                case "help": Pic("help", art, "ph-pic ph-pic--fill app__art-pic app__art-pic--help"); break;
                case "my-profile": Crop(Pic("profile", art, "ph-pic ph-pic--fill app__art-pic"), -11.85f, 6.36f, 124.05f, 82.7f); break;
            }
            var badge = E("app__badge", wobble);
            var count = T("", "t-p-lg-bold", badge);
            badge.style.display = DisplayStyle.None;
            appBadges[id] = (badge, count);
            T(label, "t-p-lg-bold app__label", app);
            string key = id;
            Pressable(app, () => TapApp(key));
            Reg("app:" + id, () => TapApp(key));
            appSlots.Add(slot);
            appWobbles.Add(wobble);
        }

        static void Crop(VisualElement e, float left, float top, float width, float height)
        {
            e.style.left = Length.Percent(left); e.style.top = Length.Percent(top);
            e.style.width = Length.Percent(width); e.style.height = Length.Percent(height);
        }

        /// <summary>The red count on an app's corner (hidden at 0); it pops in.</summary>
        void SetAppBadge(string id, int n)
        {
            if (!appBadges.TryGetValue(id, out var b)) return;
            appBadgeShown.TryGetValue(id, out int was);
            if (was == n) return;
            appBadgeShown[id] = n;
            b.count.text = n.ToString();
            bool show = n > 0;
            if (show && was <= 0)
            {
                b.badge.style.display = DisplayStyle.Flex;
                motion.Set(b.badge, scale: 0);
                motion.To(b.badge, SidPhoneMotion.Pop, scale: 1);
            }
            else if (!show) b.badge.style.display = DisplayStyle.None;
        }

        // ------------------------------------------------------------ up and away
        /// <summary>Up: the body springs from below (y 1120, scale 0.88, a 4° tilt) and the status bar, the apps and Home follow in a
        /// stagger.  Away: the body drops with an ease-in.</summary>
        void ShowPhone(bool on)
        {
            if (on == phoneUp) return;
            phoneUp = on;
            if (on)
            {
                phoneHideAt = -1;
                phoneAnchor.style.display = DisplayStyle.Flex;
                phoneDim.style.display = DisplayStyle.Flex;
                phone.pickingMode = PickingMode.Position;
                motion.Tween(phoneDim, 0.3f, SidPhoneMotion.EaseOut, opacity: 1);
                motion.To(phone, SidPhoneMotion.Phone, y: 0, scale: 1, rotate: 0);
                motion.Set(phoneStatus, y: 8, opacity: 0);
                motion.To(phoneStatus, SidPhoneMotion.Reveal, y: 0, opacity: 1, delay: 0.12f);
                for (int i = 0; i < appSlots.Count; i++)
                {
                    float delay = 0.12f + (i + 1) * 0.035f;
                    motion.Set(appSlots[i], y: 24, scale: 0.5f, opacity: 0);
                    motion.To(appSlots[i], SidPhoneMotion.Pop, y: 0, scale: 1, opacity: 1, delay: delay);
                    var badge = appBadges[Apps[i].id].badge;
                    if (badge.style.display != DisplayStyle.None)
                    {
                        motion.Set(badge, scale: 0);
                        motion.To(badge, SidPhoneMotion.Pop, scale: 1, delay: delay + 0.14f);
                    }
                }
                motion.Set(homeWrap, y: 8, opacity: 0);
                motion.To(homeWrap, SidPhoneMotion.Reveal, y: 0, opacity: 1, delay: 0.12f + (appSlots.Count + 1) * 0.035f);
            }
            else
            {
                phone.pickingMode = PickingMode.Ignore;
                motion.Tween(phoneDim, 0.3f, SidPhoneMotion.EaseOut, opacity: 0);
                motion.Tween(phone, 0.3f, SidPhoneMotion.PhoneAway, y: 1120, scale: 0.88f, rotate: 4);
                motion.Tween(phoneStatus, 0.1f, SidPhoneMotion.EaseOut, y: 8, opacity: 0);
                motion.Tween(homeWrap, 0.1f, SidPhoneMotion.EaseOut, y: 8, opacity: 0);
                foreach (var s in appSlots) motion.Tween(s, 0.1f, SidPhoneMotion.EaseOut, y: 24, scale: 0.5f, opacity: 0);
                phoneHideAt = Time.unscaledTime + 0.36f;
            }
        }

        void UpdatePhone()
        {
            if (phoneHideAt > 0 && !phoneUp && Time.unscaledTime > phoneHideAt)
            {
                phoneHideAt = -1;
                phoneAnchor.style.display = DisplayStyle.None;
                phoneDim.style.display = DisplayStyle.None;
            }
            SetAppBadge("friends", RequestCount);
            UpdateTips();
            if (!open) return;
            if (phoneApp == "car") UpdateCar();
            else if (phoneApp == "wallet") UpdateWallet();
        }

        // ------------------------------------------------------------ the apps
        void TapApp(string id)
        {
            if (!open || suspended || phoneApp != null || page != null) return;
            switch (id)
            {
                case "store":
                    // no shop inside the phone: a little "not here" shake, and where the shops are
                    Wobble(id);
                    PhoneNote("blue", "store", "Shops are in town", "Visit the shops on Beacon Avenue to buy things.");
                    break;
                case "inventory": OpenPage("inventory"); break;
                case "wallet": OpenApp("wallet"); break;
                case "friends": OpenPage("friends"); break;
                case "call-my-car": OpenApp("car"); break;
                case "my-house":
                    CloseAll(true);
                    SidHouseCatalogue.Open(false);
                    break;
                case "my-profile":
                    CloseAll(true);
                    SidAccountUI.OpenProfile();
                    break;
                case "help":
                    // everything you can press, in one window
                    CloseAll(true);
                    SidWindows.Controls();
                    break;
            }
        }

        void Wobble(string id)
        {
            int i = System.Array.FindIndex(Apps, a => a.id == id);
            if (i < 0) return;
            var w = appWobbles[i];
            StartCoroutine(motion.Keys(w, SidPhoneMotion.P.Rotate, new[] { 0f, -6, 5, -3, 0 }, 0.42f));
            StartCoroutine(motion.Keys(w, SidPhoneMotion.P.X, new[] { 0f, -3, 3, -1, 0 }, 0.42f));
        }

        /// <summary>The button under the screen: out of an app back to the apps; on the apps, the phone goes away.</summary>
        void TapNav()
        {
            if (!open || !phoneUp || driving) return;
            if (phoneApp != null) CloseApp(); else CloseAll(true);
        }
        void SetNav(bool inApp)
        {
            if (navInApp == inApp) return;
            navInApp = inApp;
            VisualElement next = inApp ? navBack : navHome, old = inApp ? navHome : navBack;
            float way = inApp ? 14 : -14;
            motion.Set(next, y: way, opacity: 0);
            motion.To(next, SidPhoneMotion.Soft, y: 0);
            motion.Tween(next, 0.14f, SidPhoneMotion.EaseOut, opacity: 1);
            motion.To(old, SidPhoneMotion.Soft, y: -way);
            motion.Tween(old, 0.14f, SidPhoneMotion.EaseOut, opacity: 0);
        }

        // ------------------------------------------------------------ the two cards beside the phone (src/screens/PhoneTips.tsx)
        /// <summary>"Welcome to your phone!" (Got it: until the phone next comes up; Don't show this again: for good, a setting) and the
        /// card about the P key.  They stand beside the phone's home screen only.</summary>
        void BuildTips()
        {
            tipWelcome = E("tipcard tipcard--welcome", stage, "Phone welcome");
            T("Welcome to\nyour phone!", "t-h5 tipcard__title", tipWelcome);
            T("Check your inventory, add friends or view your friends list, see how many coins you have, call your car, etc.", "t-p-lg t-wrap tipcard__text", tipWelcome);
            var ok = Button(tipWelcome, "primary", "large", "Got it!", null, null, () => { welcomeSeen = true; });
            ok.root.name = "Button Got it";
            var never = Button(tipWelcome, "secondary", "large", "Don’t show this again", null, null, () =>
            {
                welcomeSeen = true;
                if (SidSave.Settings == null) return;
                SidSave.Settings.hidePhoneWelcome = true;
                SidSave.SaveSettings();
            });
            never.root.name = "Button Never again";
            Reg("tips:gotit", () => { if (welcomeShown) ok.Press(); });
            Reg("tips:never", () => { if (welcomeShown) never.Press(); });
            tipKey = E("tipcard tipcard--key", stage, "Phone key tip");
            T("P", "t-p-lg-bold", E("tipcard__cap", tipKey));
            T("You can close/open your phone\nby pressing <b>P</b> on your keyboard", "t-p-lg tipcard__keytext", tipKey);
            foreach (var card in new[] { tipWelcome, tipKey })
            {
                card.pickingMode = PickingMode.Position;
                motion.Set(card, x: 64, scale: 0.9f, opacity: 0);
                card.style.display = DisplayStyle.None;
            }
        }
        void UpdateTips()
        {
            bool home = open && phoneUp && !suspended && phoneApp == null && page == null && !SidSlideTour.Busy;      // (in the tutorial Summer does the talking)
            bool welcome = home && !welcomeSeen && !(SidSave.Settings != null && SidSave.Settings.hidePhoneWelcome);
            if (welcome != welcomeShown) { welcomeShown = welcome; ShowTip(tipWelcome, welcome, 0.34f, () => welcomeShown); }
            if (home != tipsShown) { tipsShown = home; ShowTip(tipKey, home, 0.42f, () => tipsShown); }
        }
        void ShowTip(VisualElement card, bool on, float delay, System.Func<bool> shown)
        {
            if (on)
            {
                card.style.display = DisplayStyle.Flex;
                motion.Set(card, x: 64, scale: 0.9f, opacity: 0);
                motion.To(card, SidPhoneMotion.Pop, x: 0, scale: 1, opacity: 1, delay: delay);
                return;
            }
            motion.Tween(card, 0.16f, SidPhoneMotion.EaseIn, x: 36, scale: 0.96f, opacity: 0);
            card.schedule.Execute(() => { if (!shown()) card.style.display = DisplayStyle.None; }).StartingIn(200);
        }

        /// <summary>An app opens inside the phone: the grid zooms past and clears, the app grows out of its icon and its blocks follow.</summary>
        void OpenApp(string id)
        {
            if (phoneApp == id) return;
            if (phoneApp != null) RemoveAppScreen(true);
            phoneApp = id;
            apps.AddToClassList("phone__apps--away");
            int index = System.Array.FindIndex(Apps, a => a.id == (id == "car" ? "call-my-car" : id));
            appScreen = E("phone-app", phoneView, "App screen " + id);
            appScreen.pickingMode = PickingMode.Position;
            appScreen.style.transformOrigin = new TransformOrigin((index % 3) * 155.5f + 60, (index / 3) * 184 + 60);
            var parts = id == "car" ? BuildCarApp(appScreen) : BuildWalletApp(appScreen);
            SetNav(true);
            motion.Set(appScreen, scale: 0.45f, opacity: 0);
            motion.To(appScreen, SidPhoneMotion.Pop, scale: 1, opacity: 1);
            for (int i = 0; i < parts.Count; i++)
            {
                motion.Set(parts[i], y: 14, opacity: 0);
                motion.To(parts[i], SidPhoneMotion.Reveal, y: 0, opacity: 1, delay: 0.05f + i * 0.05f);
            }
        }

        void CloseApp()
        {
            if (phoneApp == null) return;
            apps.RemoveFromClassList("phone__apps--away");
            SetNav(false);
            RemoveAppScreen(false);
        }

        void RemoveAppScreen(bool now)
        {
            phoneApp = null; driving = false;
            foreach (var k in controls.Keys.Where(k => k.StartsWith("car:") || k.StartsWith("wallet:")).ToList()) controls.Remove(k);
            var s = appScreen; appScreen = null;
            if (s == null) return;
            s.pickingMode = PickingMode.Ignore;
            if (now) { motion.ForgetTree(s); s.RemoveFromHierarchy(); return; }
            motion.Tween(s, 0.14f, SidPhoneMotion.EaseIn, scale: 0.45f, opacity: 0);
            s.schedule.Execute(() => { motion.ForgetTree(s); s.RemoveFromHierarchy(); }).StartingIn(180);
        }

        // ------------------------------------------------------------ Call My Car
        VisualElement carBox, carPic, carDashes;
        Label carPlace;
        Btn carSummon, carNotNow;
        bool driving;
        float carCheckAt;

        List<VisualElement> BuildCarApp(VisualElement screen)
        {
            var parts = new List<VisualElement>();
            var scene = E("car-scene", screen, "Car scene"); parts.Add(scene);
            E("car-scene__walk", scene); E("car-scene__curb", scene); E("car-scene__road", scene);
            carDashes = E("car-scene__dashes", scene);
            for (int i = 0; i < 10; i++) E("car-scene__dash", carDashes);
            carDashes.usageHints |= UsageHints.DynamicTransform;
            carBox = E("car-scene__car", scene);
            carPic = E("car-scene__car-pic", carBox);
            carPic.usageHints |= UsageHints.DynamicTransform;
            var copy = E("carapp__copy", screen); parts.Add(copy);
            T("Deliver your car to your current location?", "t-h5 t-wrap carapp__title", copy);
            var place = E("carapp__place", copy);
            Icon("map-pin", place, "ph-icon--20");
            carPlace = T("", "t-p-md-bold carapp__place-text", place, "Car place");
            var actions = E("carapp__actions", screen); parts.Add(actions);
            carSummon = Button(actions, "primary", "large", "Summon Car", null, "car", Summon);
            carSummon.root.name = "Button Summon Car";
            carNotNow = Button(actions, "secondary", "large", "Not Now", null, null, () => { if (!driving) CloseApp(); });
            carNotNow.root.name = "Button Not Now";
            Reg("car:summon", carSummon.Press);
            Reg("car:notnow", carNotNow.Press);
            driving = false; carCheckAt = 0;
            RefreshCar();
            return parts;
        }

        /// <summary>Where you are, or why the car can't come (Summon waits until it can).</summary>
        void RefreshCar()
        {
            if (carPlace == null) return;
            string problem = Demo ? null : SidCarCall.Problem();
            var pl = SidPlayer.I;
            string where = Demo ? "Harbour Market" : pl ? SidMapMarkers.WhereIs(pl.transform.position) : "";
            carPlace.text = problem ?? where;
            carPlace.EnableInClassList("carapp__place-text--problem", problem != null);
            carPlace.EnableInClassList("t-wrap", problem != null);
            if (!driving) carSummon.Enabled = problem == null;
        }

        void Summon()
        {
            if (driving) return;
            RefreshCar();
            if (!carSummon.Enabled) return;
            driving = true;
            carSummon.Enabled = false;
            StartCoroutine(DriveOff());
        }

        /// <summary>Summon: the car rocks back, then drives out of the frame to the left, the way it faces; then the phone goes away and the real car sets off.</summary>
        IEnumerator DriveOff()
        {
            float start = Time.unscaledTime;
            var box = carBox;
            while (driving && phoneApp == "car" && box == carBox)
            {
                float k = Mathf.Clamp01((Time.unscaledTime - start) / 0.8f);
                float x = k < 0.32f ? Mathf.Lerp(0, 16, SidPhoneMotion.EaseOut.At(k / 0.32f))
                    : Mathf.Lerp(16, -440, SidPhoneMotion.DriveOff.At((k - 0.32f) / 0.68f));
                motion.Set(box, x: x);
                if (k >= 1 || SidPhoneMotion.Reduce) break;
                yield return null;
            }
            if (!driving || box != carBox) yield break;
            CloseAll(true);
            if (!Demo) SidCarCall.Call();
            else CarArrived(SidPlayer.I ? SidPlayer.I.transform.position : Vector3.zero);
        }

        void UpdateCar()
        {
            float now = Time.unscaledTime;
            // engine idle: a two-frame bob (faster while driving); lane marks run while it drives
            float period = driving ? 0.16f : 0.62f;
            if (carPic != null) carPic.style.translate = new Translate(0, (now % period) < period / 2 ? 0 : -3);
            if (carDashes != null) carDashes.style.translate = new Translate(driving ? ((now / 0.26f) % 1f) * 64 : 0, 0);
            if (!driving && now > carCheckAt) { carCheckAt = now + 0.5f; RefreshCar(); }
        }

        // ------------------------------------------------------------ Wallet
        Label walletAmount;
        VisualElement walletList;
        readonly List<VisualElement> walletSkeleton = new List<VisualElement>();
        float walletOpened;
        bool walletFilled;
        int walletShown = int.MinValue;
        static readonly SidPhoneMotion.Ease CountUp = new SidPhoneMotion.Ease(0.2f, 0.7f, 0.2f, 1);

        List<VisualElement> BuildWalletApp(VisualElement screen)
        {
            var parts = new List<VisualElement>();
            parts.Add(T("Harbour Bank", "t-h5 wallet__title", screen));
            var group = E("wallet__group", screen); parts.Add(group);
            var card = E("wallet__card", group, "Balance card");
            T("Your Balance", "t-h6-md wallet__balance-label", card);
            walletAmount = T("", "t-h3 wallet__amount", card, "Wallet amount");
            var coin = E("wallet__coin", card);
            E("wallet__coin-pic", coin);
            var actions = E("wallet__actions", group);
            var buy = Button(actions, "primary", "large", "Buy Coins", "plus", null, () =>
                PhoneNote("blue", "coin", "Coins are earned in town", "Work a shift, sell your goods, or collect the bank's daily bonus."), "mr-16");
            buy.root.name = "Button Buy Coins";
            var send = Button(actions, "secondary", "large", "Send", "send", null, () =>
            {
                // the bank's own window: transfers, the recent list in full (its daily bonus is collected at the bank itself)
                CloseAll(true);
                SidAtm.Open(true);
            });
            send.root.name = "Button Send";
            Reg("wallet:buy", buy.Press);
            Reg("wallet:send", send.Press);
            var recent = E("wallet__group", screen); parts.Add(recent);
            T("Recent Activity", "t-p-lg-bold wallet__heading", recent);
            walletList = E("wallet__list", recent, "Recent activity");
            walletSkeleton.Clear();
            for (int i = 0; i < 4; i++)
            {
                var row = E("activity", walletList);
                walletSkeleton.Add(E("activity__dot", row));
                walletSkeleton.Add(E("activity__line", row));
                E("activity__spacer", row);
                walletSkeleton.Add(E("activity__amount", row));
            }
            walletOpened = Time.unscaledTime; walletFilled = false; walletShown = int.MinValue;
            UpdateWallet();
            return parts;
        }

        /// <summary>The balance counts up once as the screen opens (82 % to 100 % in 0.8 s); the recent activity loads behind its
        /// skeleton rows, then shows your last purchases.</summary>
        void UpdateWallet()
        {
            if (walletAmount == null) return;
            var s = SidSave.State;
            int coins = Demo ? 23280 : s != null ? s.coins : 0;
            float t = Time.unscaledTime - walletOpened;
            float k = SidPhoneMotion.Reduce ? 1 : Mathf.Clamp01((t - 0.12f) / 0.8f);
            int shown = k >= 1 ? coins : Mathf.RoundToInt(coins * (0.82f + 0.18f * CountUp.At(k)));
            if (shown != walletShown) { walletShown = shown; walletAmount.text = "$" + shown.ToString("N0"); }
            if (!walletFilled)
            {
                for (int i = 0; i < walletSkeleton.Count; i++)
                {
                    int row = i / 3;
                    walletSkeleton[i].style.opacity = 0.7f + 0.3f * Mathf.Cos((t - row * 0.14f) * Mathf.PI * 2 / 1.5f);
                }
                if (t > 0.65f) FillWallet();
            }
        }

        /// <summary>The design's own four rows, for the pictures the checks take (a negative amount is coins coming in).</summary>
        static readonly List<SidExpense> DemoActivity = new List<SidExpense>
        {
            new SidExpense { what = "Furniture 3", where = "Type", amount = 3000 }, new SidExpense { what = "Buy Coins", amount = -10000 },
            new SidExpense { what = "Coffee", amount = 50 }, new SidExpense { what = "Furniture 1", amount = 1000 },
        };
        static readonly string[] FoodWords = { "coffee", "café", "cafe", "tea", "latte", "bakery", "restaurant", "market", "food", "meal" };
        static string ActivityPicture(SidExpense e)
        {
            string all = ((e.what ?? "") + " " + (e.where ?? "")).ToLowerInvariant();
            if (e.amount < 0 || all.StartsWith("sent")) return "act-coins";
            return FoodWords.Any(all.Contains) ? "act-coffee" : "act-furniture";
        }

        void FillWallet()
        {
            walletFilled = true;
            walletSkeleton.Clear();
            walletList.Clear();
            var list = (Demo ? DemoActivity : SidSave.State?.expenses ?? new List<SidExpense>()).Where(e => e != null && e.amount != 0).Take(4).ToList();
            if (list.Count == 0)
            {
                var row = E("activity", walletList);
                T("Nothing spent yet: your purchases show up here.", "t-p-md wallet__empty", row).style.flexGrow = 1;
                motion.Set(row, y: 6, opacity: 0); motion.To(row, SidPhoneMotion.Soft, y: 0, opacity: 1);
                return;
            }
            for (int i = 0; i < list.Count; i++)
            {
                var e = list[i];
                var row = E("activity", walletList, "Activity " + i);
                Pic(ActivityPicture(e), row, "activity__pic");
                var what = E("activity__what", row);
                if (!string.IsNullOrEmpty(e.where)) T(e.where, "t-p-md activity__what-where", what);
                T(e.what, "t-p-md-bold activity__what-name", what);
                T((e.amount > 0 ? "- $" : "+ $") + Mathf.Abs(e.amount).ToString("N0"), "t-p-lg-bold activity__spent", row);
                motion.Set(row, y: 8, opacity: 0);
                motion.To(row, SidPhoneMotion.Reveal, y: 0, opacity: 1, delay: i * 0.05f);
            }
        }
    }
}
