using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Draws the People &amp; friends window (SidPeople) and keeps it current: the tab redraws when the friends
    /// lists or your mutes change, and the In town rows update their distance and "talking" line a few times a second.</summary>
    public class SidPeopleView : MonoBehaviour
    {
        static readonly (string id, string label)[] Tabs = { ("town", "In town"), ("friends", "Friends"), ("requests", "Requests"), ("find", "Find players"), ("blocked", "Blocked") };
        RectTransform content, status;
        readonly Dictionary<string, Button> tabButtons = new Dictionary<string, Button>();
        readonly List<(Text label, SidNetPlayer player)> live = new List<(Text, SidNetPlayer)>();
        string tab; bool dirty; float liveAt; int townCount = -1;
        // find players
        string query = ""; List<SidFriends.Person> results; string searchNote = ""; bool searching;

        public void Build(RectTransform body, string start)
        {
            var row = SidUI.HStack(body, 10, 0, TextAnchor.MiddleLeft);
            row.Place(new Vector2(0, 1), Vector2.one, new Vector2(0, -62), Vector2.zero);
            foreach (var (id, label) in Tabs)
            {
                var k = id;
                tabButtons[id] = SidUI.Button(row, label, () => Show(k), SidUI.Style.Secondary, 21, 0, 58);
                ((RectTransform)tabButtons[id].transform).Flex(1);
            }
            content = SidUI.New("Tab", body); content.Place(Vector2.zero, Vector2.one, new Vector2(0, 54), new Vector2(0, -78));
            status = SidUI.New("Status", body); status.Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 44));
            Show(start);
        }

        void OnEnable() { SidFriends.Changed += MarkDirty; SidSocial.Changed += MarkDirty; SidInvites.Changed += MarkDirty; }
        void OnDisable() { SidFriends.Changed -= MarkDirty; SidSocial.Changed -= MarkDirty; SidInvites.Changed -= MarkDirty; }
        void MarkDirty() => dirty = true;

        public void Show(string which)
        {
            if (!content) return;
            tab = Array.Exists(Tabs, t => t.id == which) ? which : "town";
            dirty = false; live.Clear();
            SidUI.Clear(content); SidUI.Clear(status);
            foreach (var (id, label) in Tabs)
            {
                SidUI.SetChoice(tabButtons[id], id == tab);
                SidUI.SetLabel(tabButtons[id], label + Count(id));
            }
            switch (tab)
            {
                case "friends": FriendsTab(); break;
                case "requests": RequestsTab(); break;
                case "find": FindTab(); break;
                case "blocked": BlockedTab(); break;
                default: TownTab(); break;
            }
            var note = SidUI.Label(status, Footer(), 19, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleLeft, "People status");
            note.rectTransform.Fill();
        }

        static string Count(string id)
        {
            switch (id)
            {
                case "town": { int n = SidNetPlayer.All.Count(p => p && p.IsSpawned && !p.IsOwner); return n > 0 ? " (" + n + ")" : ""; }
                case "friends": { int n = SidFriends.OnlineCount; return n > 0 ? " (" + n + " online)" : ""; }
                case "requests": { int n = SidFriends.RequestCount + SidInvites.IncomingCount; return n > 0 ? " (" + n + ")" : ""; }
                default: return "";
            }
        }

        static string Footer()
        {
            if (SidAccount.Automated) return "Automated run: friends need an account.";
            if (!SidAccount.SignedIn) return "Sign in on the title screen to add friends.";
            if (!SidFriends.Available) return SidFriends.Problem.Length > 0 ? SidFriends.Problem : SidAccount.Offline ? "Offline: friends will be back when the game reconnects." : "Connecting...";
            if (!string.IsNullOrEmpty(SidFriends.Problem)) return SidFriends.Problem;
            return SidFriends.Loaded ? "Friends and requests update by themselves every few seconds." : "Loading your friends...";
        }

        void Update()
        {
            if (dirty && !searching) { Show(tab); return; }
            if (Time.unscaledTime < liveAt) return;
            liveAt = Time.unscaledTime + 0.3f;
            int here = SidNetPlayer.All.Count(p => p && p.IsSpawned && !p.IsOwner);
            if (tab == "town" && here != townCount) { Show(tab); return; }        // someone arrived or left
            foreach (var (label, player) in live) if (label && player) label.text = SidSocial.Status(player);
        }

        // ------------------------------------------------------------ pieces
        RectTransform List(out RectTransform col)
        {
            var view = SidUI.Scroll(content, out col); view.Fill();
            var v = col.gameObject.AddComponent<VerticalLayoutGroup>(); v.spacing = 12; v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            v.padding = new RectOffset(0, 12, 0, 8);
            SidUI.Fit(col);
            return view;
        }

        /// <summary>A person row: initial disc (with an online dot), name, a line about them, and buttons on the right.</summary>
        RectTransform Person(Transform parent, string name, string key, string line, bool? online, out Text lineLabel)
        {
            var card = SidUI.Panel(parent, SidUI.Cream, SidUI.RoundLg, "Person " + name);
            var r = (RectTransform)card.transform; r.Size(0, 108);
            var mono = SidUI.Monogram(r, name, 78, SidUI.SoftTint(key));
            ((RectTransform)mono.transform).At(new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(78, 78));
            if (online.HasValue)
            {
                var dot = SidUI.Icon(mono.transform, SidUI.Circle, online.Value ? SidUI.Sage : SidUI.Hex("#BDB2A6"), 22);
                ((RectTransform)dot.transform).At(new Vector2(1, 0), new Vector2(2, -2), new Vector2(22, 22));
                dot.gameObject.AddComponent<Outline>().effectColor = Color.white;
            }
            var n = SidUI.Label(r, name, 27, SidUI.Heavy, SidUI.Ink, TextAnchor.LowerLeft, "Person name");
            n.supportRichText = false; n.horizontalOverflow = HorizontalWrapMode.Overflow;
            n.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0.55f, 1), new Vector2(114, 0), new Vector2(0, -14));
            lineLabel = SidUI.Label(r, line, 20, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Person line");
            lineLabel.supportRichText = false;
            lineLabel.rectTransform.Place(Vector2.zero, new Vector2(0.55f, 0.5f), new Vector2(114, 8), new Vector2(0, -4));
            var buttons = SidUI.HStack(r, 10, 0, TextAnchor.MiddleRight);
            buttons.Place(new Vector2(0.5f, 0), Vector2.one, new Vector2(0, 0), new Vector2(-18, 0));
            return buttons;
        }

        static Button Small(Transform row, string label, Action act, SidUI.Style style = SidUI.Style.Secondary, float width = 0)
        {
            var b = SidUI.Button(row, label, act, style, 20, width > 0 ? width : Mathf.Max(130, label.Length * 12 + 40), 54);
            return b;
        }

        static void Empty(Transform col, string text) => SidUI.Label(col, text, 23, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter, "Empty").rectTransform.Size(0, 140);

        static Action<string> Report => err => { if (err != null) SidHUD.I?.Toast(err, SidUI.Coral, 5); };

        /// <summary>Invite friends sits on top of this window (closing it comes back here).</summary>
        static void InviteFriends() => SidInviteView.OpenPicker();

        // ------------------------------------------------------------ In town
        void TownTab()
        {
            List(out var col);
            var here = SidNetPlayer.All.Where(p => p && p.IsSpawned && !p.IsOwner).OrderBy(p => p.PlayerName).ToList();
            townCount = here.Count;
            if (!SidOnline.InSession) { Empty(col, "You're not in a town right now. Choose Play on the title screen to join one and invite friends."); return; }
            if (here.Count == 0)
            {
                bool invite = SidOnline.Kind == SidOnline.Link.Relay && SidFriends.Available;
                Empty(col, invite ? "Nobody else is here yet. Invite friends and they join with one click, no code needed." : "Nobody else is here yet. Share your town code (press Tab to see it) with friends.");
                if (invite)
                {
                    var bar = SidUI.HStack(col, 0, 0, TextAnchor.MiddleCenter); bar.Size(0, 60);
                    Small(bar, "Invite friends", InviteFriends, SidUI.Style.Primary, 240).name = "Button Invite friends";
                }
                return;
            }
            foreach (var p in here)
            {
                var who = p; string id = p.SocialId;
                var row = Person(col, p.PlayerName, id, SidSocial.Status(p), SidFriends.IsFriend(p.AccountId) ? true : (bool?)null, out var line);
                live.Add((line, p));
                bool muted = SidSocial.MutesVoice(id), blocked = SidSocial.IsBlocked(id);
                var mute = Small(row, muted ? "Unmute" : "Mute", () => SidSocial.SetVoiceMuted(id, who.PlayerName, !muted), SidUI.Style.Secondary, 140);
                SidUI.SetChoice(mute, muted); mute.interactable = !blocked;
                var rel = SidFriends.RelationTo(p.AccountId);
                if (!string.IsNullOrEmpty(p.AccountId) && SidFriends.Available && !blocked)
                {
                    if (rel == SidFriends.Relation.None) Small(row, "Add friend", () => SidFriends.SendRequest(who.AccountId, who.PlayerName, Report), SidUI.Style.Primary, 170);
                    else if (rel == SidFriends.Relation.Received) Small(row, "Accept", () => SidFriends.Accept(who.AccountId, Report), SidUI.Style.Primary, 140);
                    else if (rel == SidFriends.Relation.Sent) Small(row, "Request sent", null, SidUI.Style.Secondary, 170).interactable = false;
                }
                Small(row, "More...", () => SidSocial.ShowCard(who), SidUI.Style.Secondary, 130);
            }
        }

        // ------------------------------------------------------------ Friends
        void FriendsTab()
        {
            List(out var col);
            if (!SidFriends.Available) { Empty(col, Footer()); return; }
            var friends = SidFriends.Friends.ToList();
            if (friends.Count == 0) { Empty(col, SidFriends.Loaded ? "No friends yet. Find players by their nametag, or add someone you meet in town." : "Loading your friends..."); return; }
            bool canInvite = SidInvites.CanInvite(out _);
            if (canInvite)
            {
                int room = SidInvites.Room;
                var bar = SidUI.HStack(col, 12); bar.Size(0, 58);
                SidUI.Label(bar, room > 0 ? "Invite friends to your town: room for " + room + " more." : "Your town has no room for more invitations right now.", 21, SidUI.Body, SidUI.InkSoft).rectTransform.Flex();
                Small(bar, "Invite friends...", InviteFriends, SidUI.Style.Primary, 220).interactable = room > 0;
            }
            foreach (var f in friends)
            {
                var who = f;
                var invited = SidInvites.SentTo(f.uid);
                string line = invited != null ? "Invited to your town · " + SidInvites.ExpiresIn(invited)
                    : f.online ? (string.IsNullOrEmpty(f.where) ? "Online" : f.where) : "Offline" + (f.lastSeen > 0 ? " · seen " + Ago(f.lastSeen) : "");
                var row = Person(col, f.name, f.uid, line, f.online, out _);
                bool here = SidNetPlayer.All.Any(p => p && !p.IsOwner && p.AccountId == f.uid);
                if (canInvite && f.online && !here)
                {
                    if (invited != null) Small(row, "Take back", () => SidInvites.Withdraw(who.uid), SidUI.Style.Secondary, 160);
                    else Small(row, "Invite", () => SidInvites.Send(new[] { who }), SidUI.Style.Primary, 130).interactable = SidInvites.Room > 0;
                }
                if (!canInvite && f.online && !string.IsNullOrEmpty(f.code) && !here)
                {
                    var join = Small(row, "Join", () => { SidWindows.CloseAll(); SidOnline.JoinByCode(who.code); }, SidUI.Style.Primary, 120);
                    join.interactable = !SidOnline.InSession;
                }
                Small(row, "Remove", () => SidWindows.Confirm("Remove " + who.name + "?", "You'll stop being friends. You can send a new request later.", "Remove", () => SidFriends.Remove(who.uid, Report)), SidUI.Style.Secondary, 140);
                Small(row, "Block", () => SidWindows.Confirm("Block " + who.name + "?", "You'll stop being friends, they can't send you requests, and you won't hear them or see their chat.", "Block", () => SidSocial.Block(who.uid, who.name)), SidUI.Style.Danger, 120);
            }
        }

        internal static string Ago(long ms)
        {
            var span = TimeSpan.FromMilliseconds(Math.Max(0, SidFriendsClient.NowMs - ms));
            if (span.TotalMinutes < 2) return "just now";
            if (span.TotalHours < 1) return (int)span.TotalMinutes + " minutes ago";
            if (span.TotalDays < 1) return (int)span.TotalHours + (span.TotalHours < 2 ? " hour ago" : " hours ago");
            return (int)span.TotalDays + (span.TotalDays < 2 ? " day ago" : " days ago");
        }

        // ------------------------------------------------------------ Requests
        void RequestsTab()
        {
            List(out var col);
            if (!SidFriends.Available) { Empty(col, Footer()); return; }
            var incoming = SidFriends.Incoming.ToList(); var outgoing = SidFriends.Outgoing.ToList();
            var invites = SidInvites.Incoming.ToList();
            if (invites.Count > 0)
            {
                SidUI.Label(col, "Invitations to a friend's town", 20, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 34);
                foreach (var i in invites)
                {
                    var inv = i; string friend = SidInvites.SenderName(i);
                    bool checking = SidInvites.AcceptingFrom == i.from;
                    var row = Person(col, friend, i.from, SidInvites.Describe(i) + " · " + SidInvites.ExpiresIn(i), null, out _);
                    var join = Small(row, checking ? "Checking..." : "Join", () => { SidWindows.CloseAll(); SidInviteView.Accept(inv); }, SidUI.Style.Primary, 140);
                    join.interactable = !checking && SidInvites.AcceptingFrom == null;
                    Small(row, "Decline", () => SidInvites.Decline(inv), SidUI.Style.Secondary, 140).interactable = !checking;
                }
            }
            SidUI.Label(col, "Asking to be your friend", 20, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 34);
            if (incoming.Count == 0) SidUI.Label(col, "No requests right now.", 21, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 40);
            foreach (var p in incoming)
            {
                var who = p;
                var row = Person(col, p.name, p.uid, "Sent " + Ago(p.since), null, out _);
                Small(row, "Accept", () => SidFriends.Accept(who.uid, Report), SidUI.Style.Primary, 140);
                Small(row, "Decline", () => SidFriends.Decline(who.uid, Report), SidUI.Style.Secondary, 140);
                Small(row, "Block", () => SidSocial.Block(who.uid, who.name), SidUI.Style.Danger, 120);
            }
            SidUI.Label(col, "Waiting for an answer", 20, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 34);
            if (outgoing.Count == 0) SidUI.Label(col, "You haven't asked anyone.", 21, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 40);
            foreach (var p in outgoing)
            {
                var who = p;
                var row = Person(col, p.name, p.uid, "Asked " + Ago(p.since), null, out _);
                Small(row, "Cancel request", () => SidFriends.Cancel(who.uid, Report), SidUI.Style.Secondary, 200);
            }
        }

        // ------------------------------------------------------------ Find players
        void FindTab()
        {
            var col = SidUI.VStack(content, 12); col.Fill();
            if (!SidFriends.Available) { Empty(col, Footer()); return; }
            var bar = SidUI.HStack(col, 12); bar.Size(0, 64);
            var field = SidUI.Panel(bar, Color.white, SidUI.Pill, "Field Find"); ((RectTransform)field.transform).Size(0, 60).Flex(1);
            var input = field.gameObject.AddComponent<InputField>();
            var it = SidUI.Label(field.transform, "", 24, SidUI.Bold, SidUI.Ink); it.rectTransform.Fill(18);
            var ph = SidUI.Label(field.transform, "Type a nametag, e.g. Mia", 22, SidUI.Body, new Color(0.6f, 0.55f, 0.5f)); ph.rectTransform.Fill(18);
            it.supportRichText = false; it.horizontalOverflow = ph.horizontalOverflow = HorizontalWrapMode.Overflow;
            input.textComponent = it; input.placeholder = ph; input.characterLimit = SidNametag.Max; input.text = query;
            input.onEndEdit.AddListener(t => { if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Search(t); });
            var go = SidUI.Button(bar, searching ? "Searching..." : "Search", () => Search(input.text), SidUI.Style.Primary, 22, 200, 60);
            go.interactable = !searching;
            if (!string.IsNullOrEmpty(searchNote)) SidUI.Label(col, searchNote, 21, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 40);
            var listHolder = SidUI.New("Results", col); listHolder.Size(0, 560).Flex(1, 1);
            var view = SidUI.Scroll(listHolder, out var list); view.Fill();
            var v = list.gameObject.AddComponent<VerticalLayoutGroup>(); v.spacing = 12; v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            v.padding = new RectOffset(0, 12, 0, 8);
            SidUI.Fit(list);
            if (results == null) return;
            foreach (var p in results)
            {
                var who = p; var rel = SidFriends.RelationTo(p.uid);
                string line = rel == SidFriends.Relation.Friend ? "Your friend" : rel == SidFriends.Relation.Sent ? "Request sent" : rel == SidFriends.Relation.Received ? "Wants to be your friend" : rel == SidFriends.Relation.Blocked ? "Blocked" : "Sidney Harbour player";
                var row = Person(list, p.name, p.uid, line, null, out _);
                switch (rel)
                {
                    case SidFriends.Relation.None: Small(row, "Add friend", () => SidFriends.SendRequest(who.uid, who.name, Report), SidUI.Style.Primary, 170); break;
                    case SidFriends.Relation.Received: Small(row, "Accept", () => SidFriends.Accept(who.uid, Report), SidUI.Style.Primary, 140); break;
                    case SidFriends.Relation.Blocked: Small(row, "Unblock", () => SidSocial.Unblock(who.uid, who.name), SidUI.Style.Secondary, 140); break;
                }
            }
            if (!searching) input.ActivateInputField();
        }

        void Search(string text)
        {
            if (searching) return;
            query = SidNametag.Clean(text);
            searching = true; searchNote = ""; Show("find");
            SidFriends.Search(query, (found, err) =>
            {
                searching = false; results = found;
                searchNote = err ?? (found.Count == 0 ? "Nobody's nametag starts with \"" + query + "\"." : "");
                if (this && tab == "find") Show("find");
            });
        }

        // ------------------------------------------------------------ Blocked
        void BlockedTab()
        {
            List(out var col);
            var people = new List<(string id, string name)>();
            foreach (var p in SidFriends.Blocked) people.Add((p.uid, p.name));
            foreach (var m in SidSave.Settings.socialMutes) if (m.blocked && !people.Exists(x => x.id == m.id)) people.Add((m.id, string.IsNullOrEmpty(m.name) ? "A player" : m.name));
            if (people.Count == 0) { Empty(col, "You haven't blocked anyone."); return; }
            foreach (var (id, name) in people.OrderBy(x => x.name, StringComparer.OrdinalIgnoreCase))
            {
                var row = Person(col, name, id, "You won't hear them or see their chat, and they can't send you requests.", null, out _);
                var bid = id; var bname = name;
                Small(row, "Unblock", () => SidSocial.Unblock(bid, bname), SidUI.Style.Secondary, 140);
            }
        }
    }
}
