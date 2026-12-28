using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using static SidneyHarbor.Game.SidPhoneKit;

namespace SidneyHarbor.Game
{
    /// <summary>The Friends page (src/screens/Friends.tsx) with the account's real friends and requests (SidFriends), and the Add Friends
    /// window (nothing typed yet, results, nobody found, request sent).</summary>
    public sealed partial class SidPhoneScreen
    {
        // portraits and flags of players, read once from their public profile (users/$uid/stats: look, nationality)
        static readonly Dictionary<string, Texture2D> portraits = new Dictionary<string, Texture2D>();
        static readonly Dictionary<string, string> nations = new Dictionary<string, string>();
        static readonly HashSet<string> asked = new HashSet<string>();

        sealed class Person
        {
            public string uid, name, where, code;
            public bool online;
            public long lastSeen;
            public SidFriends.Person real;
        }

        // grid geometry inside the 1760 panel (32 padding)
        const float CardW = 412, CardH = 340, CardGap = 16, RowW = 836, RowH = 112, RowGap = 24;

        Shell friendsPage;
        Tabs friendTabs;
        VisualElement friendsPanel, listPane, reqPane, friendGrid, reqGrid, friendsBar;
        ScrollView friendScroll, reqScroll;
        Label onlineCount, totalCount, sortText, friendsEmptyText, reqEmpty;
        VisualElement friendsEmpty;
        VisualElement sortButton;
        string friendsTab = "friends";
        bool sortZa, friendsDirty = true, pendingAddFriends;
        readonly Dictionary<string, (VisualElement cell, VisualElement card)> friendCells = new Dictionary<string, (VisualElement, VisualElement)>();
        readonly Dictionary<string, (VisualElement cell, VisualElement row)> reqCells = new Dictionary<string, (VisualElement, VisualElement)>();
        List<Person> shownFriends = new List<Person>(), shownRequests = new List<Person>();
        string friendsSignature, requestsSignature;

        // the prototype's people, for the automated checks (Demo)
        List<Person> demoFriends, demoRequests;

        void FriendsChanged() { friendsDirty = true; }

        int RequestCount => Demo ? DemoRequests().Count : SidFriends.RequestCount;

        List<Person> DemoFriends()
        {
            if (demoFriends == null)
            {
                demoFriends = new List<Person>();
                for (int i = 0; i < 9; i++) demoFriends.Add(new Person { uid = "demo-f" + (i + 1), name = "Gojo-Satoru", where = "Coffee House", online = i < 5, code = i < 5 ? "DEMO" : "" });
            }
            return demoFriends;
        }
        List<Person> DemoRequests()
        {
            if (demoRequests == null)
                demoRequests = new[] { "Username-name", "Username-name", "Gojo-Satoru", "Username-name", "Username-name" }
                    .Select((n, i) => new Person { uid = "demo-r" + (i + 1), name = n }).ToList();
            return demoRequests;
        }

        List<Person> FriendList()
        {
            if (Demo) return DemoFriends();
            return SidFriends.Friends.Select(f => new Person { uid = f.uid, name = f.name, where = f.where, code = f.code, online = f.online, lastSeen = f.lastSeen, real = f }).ToList();
        }
        List<Person> RequestList()
        {
            if (Demo) return DemoRequests();
            return SidFriends.Incoming.Select(f => new Person { uid = f.uid, name = f.name, real = f }).ToList();
        }

        /// <summary>Why there are no friends to show (no account, offline, still loading), or null when they're available.</summary>
        static string FriendsProblem()
        {
            if (Demo || SidFriends.Available) return null;
            if (SidAccount.Automated) return "Friends need an account (automated runs have none).";
            if (!SidAccount.SignedIn) return "Sign in with an account to have friends.";
            if (SidAccount.Offline) return "You're offline right now. Friends come back when you're connected.";
            return !string.IsNullOrEmpty(SidFriends.Problem) ? SidFriends.Problem : "Friends are still loading...";
        }

        // ------------------------------------------------------------ building
        void BuildFriends()
        {
            var sh = friendsPage = NewShell("friends", "Friends");
            PageHeader(sh, out var header, "friends");
            friendTabs = NewTabs(header, new[] { ("friends", "Friends", "users"), ("requests", "Friend Request", "user") }, "friends", ChangeFriendsTab);
            friendTabs.root.name = "Friends tabs";
            sh.items.Add((friendTabs.root, "item", 0.12f));
            Reg("friends:tab:friends", () => Select(friendTabs, "friends", true));
            Reg("friends:tab:requests", () => Select(friendTabs, "requests", true));
            var add = Button(header, "primary", "large", "Add Friends", "user-plus-sharp", null, () => OpenAddFriends());
            add.root.name = "Button Add Friends";
            Reg("friends:add", add.Press);
            sh.items.Add((add.root, "item", 0.18f));

            friendsPanel = E("panel friends-panel", sh.content, "Friends panel");
            sh.items.Add((friendsPanel, "panel", 0.12f));
            // Friends
            listPane = E("friends-pane", friendsPanel, "Friends list");
            friendsBar = E("friends-bar", listPane);
            var title = E("section-title", friendsBar);
            T("Online Friends", "t-h6-alt", title);
            E("section-title__dot", title);
            onlineCount = T("0", "t-h6-alt", title, "Online count");
            totalCount = T("\u00A0/ 0", "t-h6-alt section-title__total", title, "Friend total");
            sortButton = E("sort", friendsBar, "Sort");
            sortText = T("A-Z", "t-p-lg-bold", sortButton);
            Icon("caret-down", sortButton);
            Pressable(sortButton, ToggleSort);
            Reg("friends:sort", ToggleSort);
            friendScroll = Scroll(listPane, "friends-scroll");
            friendGrid = E("friend-grid", friendScroll.contentContainer);
            friendsEmpty = E("friends-none", listPane, "Friends empty");
            Pic("friend-add", friendsEmpty, "ph-pic ph-pic--fill friends-none__pic");
            friendsEmptyText = T("", "t-h6-alt friends-none__text t-wrap", friendsEmpty, "Friends empty text");
            friendsEmpty.style.display = DisplayStyle.None;
            // Friend requests
            reqPane = E("friends-pane", friendsPanel, "Friend requests");
            reqScroll = Scroll(reqPane, "friends-scroll");
            reqGrid = E("req-grid", reqScroll.contentContainer);
            reqEmpty = T("No pending requests", "t-p-lg friends-empty friends-empty--pane t-wrap", reqPane, "Requests empty");
            reqEmpty.style.display = DisplayStyle.None;
            reqPane.style.display = DisplayStyle.None;

            var closeBox = E("page__close", sh.content);
            var close = AltButton(closeBox, "Close", () => CloseAll(true));
            close.root.name = "Button Close";
            Reg("friends:close", () => close.onClick());
            sh.items.Add((closeBox, "item", 0.18f));

            BuildAddFriends(sh);
            sh.onReveal = () =>
            {
                ShowPane(friendsTab, true);
                if (pendingAddFriends) { pendingAddFriends = false; OpenAddFriends(); }
            };
            sh.onHide = () => { HidePane(listPane); HidePane(reqPane); };
            FinishShell(sh);
        }

        static ScrollView Scroll(VisualElement parent, string cls)
        {
            var s = new ScrollView(ScrollViewMode.Vertical);
            s.AddToClassList(cls);
            s.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            s.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            s.mouseWheelScrollSize = 120;
            parent.Add(s);
            return s;
        }

        void PrepareFriends(string tab, bool addFriends)
        {
            if (tab != null && tab != friendsTab) { Select(friendTabs, tab, false); SetFriendsTab(tab, false); }
            if (addFriends)
            {
                if (page == "friends" && friendsPage.revealed) OpenAddFriends();
                else pendingAddFriends = true;
            }
            friendsDirty = true;
            RebuildFriends(false);
        }

        void FitFriendsPanel(float h)
        {
            if (friendsPanel == null) return;
            friendsPanel.style.height = friendsTab == "requests" ? h - 298 : h - 250;
        }

        // ------------------------------------------------------------ tabs and panes
        void ChangeFriendsTab(string id) => SetFriendsTab(id, true);

        void SetFriendsTab(string id, bool animate)
        {
            if (friendsTab == id) return;
            var from = friendsTab == "requests" ? reqPane : listPane;
            friendsTab = id;
            friendsPanel.EnableInClassList("friends-panel--requests", id == "requests");
            FitFriendsPanel(stage.layout.height > 0 ? stage.layout.height : 1080);
            if (animate && friendsPage.revealed) { HidePane(from); ShowPane(id, true); }
            else
            {
                listPane.style.display = id == "friends" ? DisplayStyle.Flex : DisplayStyle.None;
                reqPane.style.display = id == "requests" ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        /// <summary>A tab's content: its pieces stagger in (0.035 s apart, after 0.14 s) once its tab is picked and the page has landed.</summary>
        void ShowPane(string id, bool animate)
        {
            var pane = id == "requests" ? reqPane : listPane;
            pane.style.display = DisplayStyle.Flex;
            pane.pickingMode = PickingMode.Ignore;
            var parts = PaneParts(pane);
            for (int i = 0; i < parts.Count; i++)
            {
                if (animate) { motion.Set(parts[i], y: 14, scale: 0.92f, opacity: 0); motion.To(parts[i], SidPhoneMotion.Reveal, y: 0, scale: 1, opacity: 1, delay: 0.14f + Mathf.Min(i, 24) * 0.035f); }
                else motion.Set(parts[i], y: 0, scale: 1, opacity: 1);
            }
        }

        void HidePane(VisualElement pane)
        {
            var parts = PaneParts(pane);
            for (int i = parts.Count - 1, j = 0; i >= 0; i--, j++)
                motion.Tween(parts[i], 0.12f, SidPhoneMotion.EaseIn, y: 14, scale: 0.92f, opacity: 0, delay: Mathf.Min(j, 24) * 0.012f);
            pane.schedule.Execute(() =>
            {
                bool showing = (pane == listPane && friendsTab == "friends") || (pane == reqPane && friendsTab == "requests");
                if (!showing || page != "friends") pane.style.display = DisplayStyle.None;
            }).StartingIn(260);
        }

        List<VisualElement> PaneParts(VisualElement pane)
        {
            var parts = new List<VisualElement>();
            if (pane == listPane)
            {
                parts.Add(friendsBar);
                foreach (var p in shownFriends.OrderBy(SlotOf)) if (friendCells.TryGetValue(p.uid, out var c)) parts.Add(c.card);
            }
            else foreach (var p in shownRequests) if (reqCells.TryGetValue(p.uid, out var c)) parts.Add(c.row);
            return parts;
        }

        void ToggleSort()
        {
            if (page != "friends") return;
            sortZa = !sortZa;
            sortButton.EnableInClassList("sort--za", sortZa);
            sortText.text = sortZa ? "Z-A" : "A-Z";
            motion.Set(sortText, y: 10, opacity: 0); motion.To(sortText, SidPhoneMotion.Soft, y: 0, opacity: 1);
            PlaceFriendCells();
        }

        // ------------------------------------------------------------ the friends and requests themselves
        /// <summary>Online first, then by name in the chosen direction.  The cards keep their elements; only their cell changes, so a
        /// re-sort glides (the cells' translate transition).</summary>
        int SlotOf(Person p)
        {
            var ordered = shownFriends.Select((f, i) => (f, i)).OrderByDescending(x => x.f.online)
                .ThenBy(x => x.f.name, sortZa ? (IComparer<string>)new Reverse() : StringComparer.OrdinalIgnoreCase).ThenBy(x => x.i).Select(x => x.f).ToList();
            return ordered.IndexOf(p);
        }
        sealed class Reverse : IComparer<string> { public int Compare(string a, string b) => -StringComparer.OrdinalIgnoreCase.Compare(a, b); }

        void RebuildFriends(bool animate)
        {
            if (!friendsDirty) return;
            friendsDirty = false;
            string problem = FriendsProblem();
            var friends = problem == null ? FriendList() : new List<Person>();
            var requests = problem == null ? RequestList() : new List<Person>();
            // (what the cards' buttons depend on too: the session, room for invitations, who is here)
            string town = Demo ? "" : SidOnline.InSession + ":" + SidInvites.Room + ":" + SidInvites.CanInvite(out _);
            string fs = town + "#" + string.Join("|", friends.Select(f => f.uid + ":" + f.name + ":" + f.online + ":" + f.where + ":" + f.code + ":" + InviteState(f) + ":" + (!Demo && InTown(f.uid))));
            string rs = string.Join("|", requests.Select(r => r.uid + ":" + r.name));
            SetBadge(friendTabs, "requests", requests.Count, motion);
            onlineCount.text = friends.Count(f => f.online).ToString();
            totalCount.text = "\u00A0/ " + friends.Count;
            friendsEmptyText.text = problem ?? "You don’t have any friends added yet.";
            friendsEmpty.style.display = friends.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            reqEmpty.text = problem ?? "No pending requests";
            reqEmpty.style.display = requests.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (fs != friendsSignature) { friendsSignature = fs; SyncFriendCells(friends, animate); }
            if (rs != requestsSignature) { requestsSignature = rs; SyncRequestCells(requests, animate); }
        }

        void SyncFriendCells(List<Person> friends, bool animate)
        {
            var keep = new HashSet<string>(friends.Select(f => f.uid));
            foreach (var uid in friendCells.Keys.Where(k => !keep.Contains(k)).ToList())
            {
                var (cell, card) = friendCells[uid];
                friendCells.Remove(uid);
                motion.Tween(card, 0.16f, SidPhoneMotion.EaseIn, scale: 0.86f, opacity: 0);
                cell.schedule.Execute(() => { motion.ForgetTree(cell); cell.RemoveFromHierarchy(); }).StartingIn(180);
            }
            foreach (var k in controls.Keys.Where(k => k.StartsWith("friends:wave:") || k.StartsWith("friends:join:")).ToList()) controls.Remove(k);
            shownFriends = friends;
            for (int i = 0; i < friends.Count; i++)
            {
                var f = friends[i];
                if (friendCells.TryGetValue(f.uid, out var existing)) { existing.cell.RemoveFromHierarchy(); }
                var made = FriendCard(f, i);
                if (existing.cell != null) motion.ForgetTree(existing.cell);
                friendCells[f.uid] = made;
                bool live = page == "friends" && friendsPage.revealed && friendsTab == "friends";
                if (existing.cell == null && animate && live) { motion.Set(made.card, scale: 0.86f, opacity: 0); motion.To(made.card, SidPhoneMotion.Pop, scale: 1, opacity: 1); }
                else if (!live) motion.Set(made.card, y: 14, scale: 0.92f, opacity: 0);
            }
            PlaceFriendCells();
        }

        void PlaceFriendCells()
        {
            foreach (var f in shownFriends)
            {
                if (!friendCells.TryGetValue(f.uid, out var c)) continue;
                int slot = SlotOf(f);
                c.cell.style.translate = new Translate((slot % 4) * (CardW + CardGap), (slot / 4) * (CardH + CardGap));
            }
            int rows = Mathf.CeilToInt(shownFriends.Count / 4f);
            friendGrid.style.height = rows > 0 ? rows * CardH + (rows - 1) * CardGap + 32 : 0;
        }

        (VisualElement cell, VisualElement card) FriendCard(Person f, int index)
        {
            var cell = E("friend-cell", friendGrid, "Friend " + f.name);
            var card = E("friend", cell);
            card.pickingMode = PickingMode.Position;
            var avWrap = E("friend__avatar", card);
            var avatar = Avatar(avWrap, "lg", PortraitOf(f.uid));
            avatar.name = "Avatar " + f.uid;
            if (f.online) E("friend__status", avWrap);
            var text = E("friend__text", card);
            T(f.name, "t-p-lg-bold friend__name", text);
            var place = E("friend__place", text);
            Icon("map-pin", place, "ph-icon--16");
            T(PlaceOf(f), "t-p-md", place);
            if (f.online)
            {
                var actions = E("friend__actions", card);
                var who = f;
                Btn wave = null;
                wave = IconButton(actions, "secondary", "md", "hand", () => Wave(who, wave), 0, "mr-16");
                wave.root.name = "Button Wave";
                var (label, enabled, act) = JoinAction(f);
                var join = Button(actions, "primary", "medium", label, null, label == "Join" ? "arrow-right" : null, act);
                join.root.name = "Button " + label;
                join.Enabled = enabled;
                Reg("friends:wave:" + index, wave.Press);
                Reg("friends:join:" + index, join.Press);
            }
            return (cell, card);
        }

        string PlaceOf(Person f)
        {
            if (Demo) return f.where;
            if (InTown(f.uid)) return "In your town";
            if (f.online) return string.IsNullOrEmpty(f.where) ? "Online" : f.where;
            return f.lastSeen > 0 ? "Seen " + SidPeopleView.Ago(f.lastSeen) : "Offline";
        }

        static bool InTown(string uid) => !string.IsNullOrEmpty(uid) && SidNetPlayer.All.Any(p => p && p.IsSpawned && !p.IsOwner && p.AccountId == uid);

        static string InviteState(Person f) => Demo || f.real == null ? "" : SidInvites.SentTo(f.uid) != null ? "invited" : "";

        /// <summary>The card's main button, as in People & friends: Join a friend's open town; from your own online town, Invite them;
        /// nothing to do when they're already here.</summary>
        (string label, bool enabled, Action act) JoinAction(Person f)
        {
            if (Demo) return ("Join", true, () => { });
            if (InTown(f.uid)) return ("In town", false, null);
            bool canInvite = SidInvites.CanInvite(out _);
            if (canInvite)
            {
                if (SidInvites.SentTo(f.uid) != null) return ("Invited", false, null);
                return ("Invite", SidInvites.Room > 0, () =>
                {
                    if (f.real == null) return;
                    SidInvites.Send(new[] { f.real });
                    ShowBanner(friendsPage.bannerSlot, "blue", "friends", "Invitation sent!", "To " + f.name, 3.5f);
                    friendsDirty = true;
                });
            }
            string code = f.code;
            return ("Join", !string.IsNullOrEmpty(code) && !SidOnline.InSession && SidOnline.PlayTogetherAvailable, () =>
            {
                CloseAll(true);
                SidWindows.CloseAll();
                SidOnline.JoinByCode(code);
            });
        }

        /// <summary>Wave: the hand waves on its button and a banner says so; when the friend is in your town your character waves too.</summary>
        void Wave(Person f, Btn button)
        {
            if (page != "friends") return;
            if (button?.lead != null) StartCoroutine(motion.Keys(button.lead, SidPhoneMotion.P.Rotate, new[] { 0f, 18, -10, 14, -6, 0 }, 0.62f));
            string me = Demo ? "player-username" : !string.IsNullOrEmpty(SidAccount.Nametag) ? SidAccount.Nametag : SidSave.Settings?.playerName;
            ShowBanner(friendsPage.bannerSlot, "blue", "wave", "You waved at " + f.name + "!", "From “" + me + "”", 2.6f);
            if (!Demo && InTown(f.uid) && SidPlayer.I) SidPlayer.I.PlayEmote(1);
        }

        void SyncRequestCells(List<Person> requests, bool animate)
        {
            var keep = new HashSet<string>(requests.Select(r => r.uid));
            foreach (var uid in reqCells.Keys.Where(k => !keep.Contains(k)).ToList())
            {
                var (cell, row) = reqCells[uid];
                reqCells.Remove(uid);
                motion.Tween(row, 0.16f, SidPhoneMotion.EaseIn, scale: 0.86f, opacity: 0);
                cell.schedule.Execute(() => { motion.ForgetTree(cell); cell.RemoveFromHierarchy(); }).StartingIn(180);
            }
            foreach (var k in controls.Keys.Where(k => k.StartsWith("req:")).ToList()) controls.Remove(k);
            shownRequests = requests;
            bool live = page == "friends" && friendsPage.revealed && friendsTab == "requests";
            for (int i = 0; i < requests.Count; i++)
            {
                var r = requests[i];
                if (!reqCells.TryGetValue(r.uid, out var c))
                {
                    c = RequestRow(r);
                    reqCells[r.uid] = c;
                    if (live && animate) { motion.Set(c.row, scale: 0.86f, opacity: 0); motion.To(c.row, SidPhoneMotion.Pop, scale: 1, opacity: 1); }
                    else if (!live) motion.Set(c.row, y: 14, scale: 0.92f, opacity: 0);
                }
                c.cell.style.translate = new Translate((i % 2) * (RowW + RowGap), (i / 2) * (RowH + RowGap));
                string uid = r.uid;
                Reg("req:accept:" + i, () => Answer(uid, true));
                Reg("req:decline:" + i, () => Answer(uid, false));
            }
            int rows = Mathf.CeilToInt(requests.Count / 2f);
            reqGrid.style.height = rows > 0 ? rows * RowH + (rows - 1) * RowGap + 32 : 0;
        }

        (VisualElement cell, VisualElement row) RequestRow(Person r)
        {
            var cell = E("req-cell", reqGrid, "Request " + r.name);
            var row = E("request", cell);
            row.pickingMode = PickingMode.Position;
            var who = E("request__who", row);
            var avatar = Avatar(who, "md", PortraitOf(r.uid));
            avatar.name = "Avatar " + r.uid;
            var text = E("request__text", who);
            Country(text, r.uid);
            T(r.name, "t-p-lg-bold request__name", text);
            var actions = E("request__actions", row);
            string uid = r.uid;
            var decline = IconButton(actions, "secondary", "md", "close", () => Answer(uid, false), 0, "mr-8");
            decline.root.name = "Button Decline";
            var accept = IconButton(actions, "primary", "md", "check", () => Answer(uid, true));
            accept.root.name = "Button Accept";
            return (cell, row);
        }

        /// <summary>A player's flag and country (their profile's nationality); Canada in the prototype's people.</summary>
        void Country(VisualElement parent, string uid)
        {
            var row = E("request__country", parent, "Country");
            E("request__flag", row, "Flag");
            T("", "t-p-md", row, "Country name");
            SetCountry(row, Demo ? "ca" : NationOf(uid));
        }
        static void SetCountry(VisualElement row, string code)
        {
            var flag = row.Q("Flag"); var name = row.Q<Label>("Country name");
            var tex = Flag(code);
            flag.style.backgroundImage = tex ? new StyleBackground(tex) : new StyleBackground(StyleKeyword.Null);
            flag.style.display = tex ? DisplayStyle.Flex : DisplayStyle.None;
            name.text = string.IsNullOrEmpty(code) ? "Sidney Harbour" : SidNationality.Name(code);
        }

        /// <summary>Accept or decline: the row leaves at once (the others close the gap); the answer goes to the server.</summary>
        void Answer(string uid, bool accept)
        {
            if (page != "friends") return;
            var r = shownRequests.FirstOrDefault(x => x.uid == uid);
            if (r == null) return;
            if (Demo)
            {
                DemoRequests().Remove(r);
                if (accept) DemoFriends().Add(new Person { uid = "demo-a-" + uid, name = r.name, where = "Coffee House", online = true, code = "DEMO" });
                friendsDirty = true;
                RebuildFriends(true);
                return;
            }
            var list = shownRequests.Where(x => x.uid != uid).ToList();
            SyncRequestCells(list, true);
            requestsSignature = null;
            Action<string> done = err =>
            {
                if (err != null) ShowBanner(friendsPage.bannerSlot, "blue", "friends", "That didn't go through", err, 4f);
                else if (accept) ShowBanner(friendsPage.bannerSlot, "green", "friends", "You're friends with " + r.name + "!", "Find them on the Friends tab.", 3.5f);
                friendsDirty = true;
            };
            if (accept) SidFriends.Accept(uid, done); else SidFriends.Decline(uid, done);
        }

        // ------------------------------------------------------------ portraits and flags
        Texture2D PortraitOf(string uid)
        {
            if (Demo || string.IsNullOrEmpty(uid)) return null;
            if (portraits.TryGetValue(uid, out var t)) return t;
            Ask(uid);
            return null;
        }
        string NationOf(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return null;
            if (nations.TryGetValue(uid, out var n)) return n;
            Ask(uid);
            return null;
        }
        void Ask(string uid)
        {
            if (Demo || asked.Contains(uid) || !SidFriends.Available) return;
            asked.Add(uid);
            SidFriends.PublicStats(uid, (look, nationality) =>
            {
                Texture2D tex = null;
                try { tex = string.IsNullOrEmpty(look) ? null : SidProfileScreen.PassportPortrait(look); } catch (Exception) { }
                portraits[uid] = tex;
                nations[uid] = nationality;
                if (this) ApplyPerson(uid);
            });
        }
        /// <summary>A portrait or flag has arrived: put it on every card, row and search result of that player.</summary>
        void ApplyPerson(string uid)
        {
            if (stage == null) return;
            portraits.TryGetValue(uid, out var tex);
            nations.TryGetValue(uid, out var code);
            stage.Query<VisualElement>("Avatar " + uid).ForEach(a => SetAvatar(a, tex));
            foreach (var holder in new[] { friendCells.TryGetValue(uid, out var f) ? f.cell : null, reqCells.TryGetValue(uid, out var r) ? r.cell : null, addfRows.TryGetValue(uid, out var a2) ? a2 : null })
            {
                var row = holder?.Q("Country");
                if (row != null) SetCountry(row, code);
            }
        }

        // ------------------------------------------------------------ Add Friends (the attached frames)
        VisualElement addfLayer, addfDim, addfCard, addfField, addfEmpty, addfList, addfThumb, addfBar;
        TextField addfInput;
        Label addfPlaceholder, addfNote;
        ScrollView addfScroll;
        bool addfOpen;
        float searchAt = -1;
        int searchToken;
        string searched;
        readonly Dictionary<string, VisualElement> addfRows = new Dictionary<string, VisualElement>();
        readonly HashSet<string> sentTo = new HashSet<string>();

        void BuildAddFriends(Shell sh)
        {
            addfLayer = E("addf-layer", sh.root, "Add Friends layer");
            addfLayer.pickingMode = PickingMode.Position;
            addfDim = E("addf-dim", addfLayer);
            addfDim.pickingMode = PickingMode.Position;
            addfDim.RegisterCallback<ClickEvent>(_ => CloseAddFriends(true));
            addfCard = E("addf", addfLayer, "Add Friends");
            addfCard.pickingMode = PickingMode.Position;
            var head = E("addf__head", addfCard);
            var words = E("", head);
            T("Add Friends", "t-h3 addf__title", words);
            T("Enter your friend’s username", "t-p-md addf__sub", words);
            var close = IconButton(head, "secondary", "sm", "close", () => CloseAddFriends(true), 0, "addf__close");
            close.root.name = "Button Close Add Friends";
            Reg("addf:close", close.Press);

            addfField = E("addf__field", addfCard, "Search field");
            Icon("user-plus-sharp", addfField);
            addfInput = new TextField { name = "Search", maxLength = SidNametag.Max, isDelayed = false };
            addfInput.AddToClassList("addf__input");
            addfField.Add(addfInput);
            addfPlaceholder = T("Search by username", "t-p-md addf__placeholder", addfField);
            addfInput.RegisterValueChangedCallback(e =>
            {
                addfPlaceholder.style.display = string.IsNullOrEmpty(e.newValue) ? DisplayStyle.Flex : DisplayStyle.None;
                SearchSoon(0.4f);
            });
            addfInput.RegisterCallback<FocusInEvent>(_ => addfField.AddToClassList("is-active"));
            addfInput.RegisterCallback<FocusOutEvent>(_ => addfField.EnableInClassList("is-active", !string.IsNullOrEmpty(addfInput.value)));
            addfInput.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) SearchSoon(0);
            }, TrickleDown.TrickleDown);

            addfEmpty = E("addf__empty", addfCard, "Add Friends empty");
            Pic("friend-add", addfEmpty, "ph-pic ph-pic--fill addf__empty-pic");
            addfNote = T("", "t-h6-alt addf__note", addfEmpty, "Add Friends note");
            addfList = E("addf__list", addfCard, "Search results");
            addfScroll = Scroll(addfList, "addf__scroll");
            addfBar = E("addf__bar", addfList);
            addfThumb = E("addf__thumb", addfBar);
            addfThumb.usageHints |= UsageHints.DynamicTransform;
            addfList.style.display = DisplayStyle.None;
            addfLayer.style.display = DisplayStyle.None;
        }

        /// <summary>UI Toolkit's blur needs its shader in the build (GraphicsSettings, Always Included Shaders): without it every
        /// styled frame would throw, so the page behind is then only dimmed.</summary>
        public static bool CanBlur => Shader.Find("Hidden/UIR/GaussianBlur");

        void OpenAddFriends()
        {
            if (page != "friends") return;
            if (!friendsPage.revealed) { pendingAddFriends = true; return; }
            if (addfOpen) { addfInput.Focus(); return; }
            addfOpen = true;
            if (CanBlur) friendsPage.root.AddToClassList("page--blurred");
            addfLayer.style.display = DisplayStyle.Flex;
            addfInput.SetValueWithoutNotify("");
            addfPlaceholder.style.display = DisplayStyle.Flex;
            addfField.RemoveFromClassList("is-active");
            ShowResults(null, FriendsProblem());
            motion.Set(addfDim, opacity: 0);
            motion.Tween(addfDim, 0.2f, SidPhoneMotion.EaseOut, opacity: 1);
            motion.Set(addfCard, y: 24, scale: 0.92f, opacity: 0);
            motion.To(addfCard, SidPhoneMotion.Pop, y: 0, scale: 1, opacity: 1);
            addfInput.SetEnabled(Demo || SidFriends.Available);
            addfInput.schedule.Execute(() => { if (addfOpen) addfInput.Focus(); }).StartingIn(60);
            SidAudio.Play("ui_open", 0.4f, true);
        }

        void CloseAddFriends(bool animate)
        {
            if (!addfOpen) return;
            addfOpen = false;
            friendsPage.root.RemoveFromClassList("page--blurred");
            searchAt = -1; searchToken++;
            addfInput.Blur();
            foreach (var k in controls.Keys.Where(k => k.StartsWith("addf:send:")).ToList()) controls.Remove(k);
            if (!animate) { addfLayer.style.display = DisplayStyle.None; return; }
            motion.Tween(addfDim, 0.16f, SidPhoneMotion.EaseIn, opacity: 0);
            motion.Tween(addfCard, 0.14f, SidPhoneMotion.EaseIn, y: 12, scale: 0.94f, opacity: 0);
            addfLayer.schedule.Execute(() => { if (!addfOpen) addfLayer.style.display = DisplayStyle.None; }).StartingIn(180);
        }

        void SearchSoon(float seconds) { if (addfOpen) searchAt = Time.unscaledTime + seconds; }

        const string NobodyFound = "We haven’t found any neighbor with this username.";
        void RunSearch()
        {
            searchAt = -1;
            string text = (addfInput.value ?? "").Trim();
            int token = ++searchToken;
            if (text.Length < 2) { searched = null; ShowResults(null, text.Length == 1 ? "Type at least two letters of their username." : FriendsProblem()); return; }
            if (text == searched && addfRows.Count > 0) return;
            searched = text;
            if (Demo)
            {
                var names = new[] { "Gojo-Satoru223", "Gojo-salsa-2131", "Gorillaz-w2032", "Gorillaz-w2033" };
                var hits = names.Select((n, i) => new Person { uid = "demo-s" + i, name = n })
                    .Where(p => text.StartsWith("go", StringComparison.OrdinalIgnoreCase) || p.name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                ShowResults(hits, hits.Count == 0 ? NobodyFound : null);
                return;
            }
            addfNote.text = "Searching...";
            SidFriends.Search(text, (list, err) =>
            {
                if (token != searchToken || !addfOpen) return;
                var hits = (list ?? new List<SidFriends.Person>()).Where(p => p != null && p.uid != SidSave.AccountId)
                    .Select(p => new Person { uid = p.uid, name = p.name, real = p }).ToList();
                ShowResults(hits, err ?? (hits.Count == 0 ? NobodyFound : null));
            });
        }

        /// <summary>The empty state (the add-friends picture, and a note when there is something to say), or a row per player found.</summary>
        void ShowResults(List<Person> hits, string note)
        {
            foreach (var k in controls.Keys.Where(k => k.StartsWith("addf:send:")).ToList()) controls.Remove(k);
            addfRows.Clear();
            addfScroll.contentContainer.Clear();
            bool any = hits != null && hits.Count > 0;
            addfList.style.display = any ? DisplayStyle.Flex : DisplayStyle.None;
            addfEmpty.style.display = any ? DisplayStyle.None : DisplayStyle.Flex;
            addfNote.text = note ?? "";
            // (with something to say the picture is smaller and the words stand under it)
            addfEmpty.EnableInClassList("addf__empty--note", !string.IsNullOrEmpty(note));
            addfNote.style.display = string.IsNullOrEmpty(note) ? DisplayStyle.None : DisplayStyle.Flex;
            if (!any) return;
            for (int i = 0; i < hits.Count; i++)
            {
                var p = hits[i];
                var row = E("find-row", addfScroll.contentContainer, "Result " + p.name);
                row.pickingMode = PickingMode.Position;
                var who = E("find-row__who", row);
                var avatar = Avatar(who, "sm", PortraitOf(p.uid));
                avatar.name = "Avatar " + p.uid;
                var text = E("request__text", who);
                Country(text, p.uid);
                T(p.name, "t-p-lg-bold request__name", text);
                Btn send = null;
                send = IconButton(row, "primary", "md", "arrow-bar", () => SendRequest(p, send));
                send.root.name = "Button Send request";
                var rel = Demo ? (sentTo.Contains(p.uid) ? SidFriends.Relation.Sent : SidFriends.Relation.None) : SidFriends.RelationTo(p.uid);
                if (rel == SidFriends.Relation.Received) SidPhoneKit.SetIcon(send.lead, "check");
                send.Enabled = rel == SidFriends.Relation.None || rel == SidFriends.Relation.Received;
                if (!string.IsNullOrEmpty(p.uid)) addfRows[p.uid] = row;
                Reg("addf:send:" + i, send.Press);
                motion.Set(row, y: 10, opacity: 0);
                motion.To(row, SidPhoneMotion.Reveal, y: 0, opacity: 1, delay: i * 0.04f);
            }
        }

        /// <summary>Send (or, for someone who asked first, accept): the button greys out and the success banner rises.</summary>
        void SendRequest(Person p, Btn button)
        {
            if (!addfOpen || button == null || !button.Enabled) return;
            button.Enabled = false;
            if (Demo)
            {
                sentTo.Add(p.uid);
                SentBanner(p.name);
                return;
            }
            bool accept = SidFriends.RelationTo(p.uid) == SidFriends.Relation.Received;
            Action<string> done = err =>
            {
                if (err != null)
                {
                    if (button.root.panel != null) button.Enabled = true;
                    ShowBanner(friendsPage.bannerSlot, "blue", "friend-add", "Couldn't send the request", err, 4f);
                    return;
                }
                if (accept) ShowBanner(friendsPage.bannerSlot, "green", "friends", "You're friends with " + p.name + "!", "They had asked you first.", 3.5f);
                else SentBanner(p.name);
                friendsDirty = true;
            };
            if (accept) SidFriends.Accept(p.uid, done); else SidFriends.SendRequest(p.uid, p.name, done);
        }

        void SentBanner(string name) => ShowBanner(friendsPage.bannerSlot, "green", "friend-add", "Friend request sent successfully!", "To <b>" + name + "</b>", 3.5f);

        // ------------------------------------------------------------ every frame (the page is up)
        float friendsCheckAt;
        void UpdateFriends()
        {
            float now = Time.unscaledTime;
            if (now > friendsCheckAt) { friendsCheckAt = now + 1; friendsDirty = true; }      // (cheap: nothing is rebuilt unless it changed)
            if (friendsDirty && (page != "friends" || friendsPage.revealed || !friendsPage.open)) RebuildFriends(true);
            if (addfOpen && searchAt > 0 && now >= searchAt) RunSearch();
            if (addfOpen && addfList.style.display != DisplayStyle.None)
            {
                // the scrollbar: a thumb that shows how much of the list is in view, and where
                float view = addfScroll.contentViewport.layout.height, content = addfScroll.contentContainer.layout.height, track = addfBar.layout.height;
                bool more = content > view + 1 && view > 0;
                addfThumb.style.display = more ? DisplayStyle.Flex : DisplayStyle.None;
                if (more)
                {
                    float size = Mathf.Max(48, track * view / content);
                    addfThumb.style.height = size;
                    float k = Mathf.Clamp01(addfScroll.scrollOffset.y / (content - view));
                    addfThumb.style.translate = new Translate(0, k * (track - size));
                }
            }
        }
    }
}
