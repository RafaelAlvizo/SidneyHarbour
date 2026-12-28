using System;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The title screen's Friends activity card, top right: friends playing now (with Join when
    /// their town has room) and the ones seen most recently, redrawn whenever the friends lists change (SidFriends).</summary>
    public sealed class SidTitleFriends : MonoBehaviour
    {
        const float Width = 440, Pad = 18, Gap = 8, Inner = Width - Pad * 2, PersonHeight = 52, JoinWidth = 86;
        const int MostOnline = 3, MostRecent = 2;
        RectTransform holder, card, col;
        float height;
        bool dirty;

        /// <summary>Build the card in the title's root, top right of the title.</summary>
        public static RectTransform Card(RectTransform menu)
        {
            var r = SidUI.New("Friends activity", menu).At(new Vector2(1, 1), new Vector2(-40, -50), new Vector2(Width, 200));
            var view = r.gameObject.AddComponent<SidTitleFriends>(); view.holder = r; view.card = SidTitleEvents.Card(r);
            view.Build();
            return r;
        }

        void OnEnable() => SidFriends.Changed += MarkDirty;
        void OnDisable() => SidFriends.Changed -= MarkDirty;
        void MarkDirty() => dirty = true;
        void Update() { if (dirty) { dirty = false; Build(); } }

        void Build()
        {
            if (col) { col.gameObject.SetActive(false); Destroy(col.gameObject); }
            col = SidUI.VStack(card, Gap, (int)Pad); col.Fill();
            height = Pad * 2 - Gap;
            var head = SidUI.HStack(col, 10); Row(head, 34);
            SidUI.Icon(head, SidUI.Circle, SidUI.Sage, 12);
            var heading = SidUI.Label(head, "Friends activity", 22, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleLeft, "Friends heading");
            heading.rectTransform.Flex();
            SidUI.OneLine(heading, Inner - 12 - 10 - 110 - 10, 34);   // beside the dot and the online count
            if (!SidFriends.Available || !SidFriends.Loaded)
            {
                Note(SidAccount.Offline ? "You're offline. Your friends will show up when the game reconnects."
                    : !string.IsNullOrEmpty(SidFriends.Problem) ? SidFriends.Problem : "Loading your friends...");
            }
            else
            {
                var count = SidUI.Label(head, SidFriends.OnlineCount + " online", 16, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleRight, "Friends online");
                count.rectTransform.Size(110, 34);
                var friends = SidFriends.Friends.ToList();
                if (friends.Count == 0)
                {
                    Note("No friends yet. Add players you meet in town, or find them by their nametag.");
                    Link("Find players", () => SidPeople.Open("find"));
                }
                else
                {
                    Section("Playing now");
                    var online = friends.Where(f => f.online).Take(MostOnline).ToList();
                    if (online.Count == 0) Note("Nobody's online right now.");
                    foreach (var f in online) Person(f, string.IsNullOrEmpty(f.where) ? "Online" : f.where, !string.IsNullOrEmpty(f.code));
                    var recent = friends.Where(f => !f.online && f.lastSeen > 0).OrderByDescending(f => f.lastSeen).Take(MostRecent).ToList();
                    if (recent.Count > 0) Section("Recently");
                    foreach (var f in recent) Person(f, "Seen " + SidPeopleView.Ago(f.lastSeen), false);
                    Link("See all friends", () => SidPeople.Open("friends"));
                }
            }
            holder.sizeDelta = new Vector2(Width, height);
        }

        void Row(RectTransform r, float h) { r.Size(0, h); height += h + Gap; }

        void Note(string text)
        {
            var t = SidUI.Label(col, text, 17, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Friends note");
            Row(t.rectTransform, SidUI.TextHeight(t, Inner) + 4);
        }

        void Section(string text)
        {
            var t = SidUI.Label(col, text, 15, SidUI.Heavy, SidUI.Sage, TextAnchor.LowerLeft, "Friends section");
            Row(t.rectTransform, 24);
            SidUI.OneLine(t, Inner, 24);
        }

        void Link(string label, Action open)
        {
            var b = SidUI.Button(col, label, open, SidUI.Style.Ghost, 18, 0, 40);
            b.GetComponentInChildren<UnityEngine.UI.Text>().color = SidUI.Sea;
            Row((RectTransform)b.transform, 40);
        }

        /// <summary>A friend: initial disc (with an online dot), name, a line about them, and Join when they can be joined.</summary>
        void Person(SidFriends.Person f, string line, bool joinable)
        {
            var r = SidUI.New("Person " + f.name, col); Row(r, PersonHeight);
            var mono = SidUI.Monogram(r, f.name, 42, SidUI.SoftTint(f.uid));
            ((RectTransform)mono.transform).At(new Vector2(0, 0.5f), Vector2.zero, new Vector2(42, 42));
            if (f.online)
            {
                var dot = SidUI.Icon(mono.transform, SidUI.Circle, SidUI.Sage, 14);
                ((RectTransform)dot.transform).At(new Vector2(1, 0), new Vector2(2, -2), new Vector2(14, 14));
                dot.gameObject.AddComponent<UnityEngine.UI.Outline>().effectColor = SidUI.Cream;
            }
            joinable &= SidOnline.PlayTogetherAvailable;         // SH-088: no Join while Play Together is closed
            float right = joinable ? JoinWidth + 10 : 0;
            var name = SidUI.Label(r, f.name, 18, SidUI.Heavy, SidUI.Ink, TextAnchor.LowerLeft, "Friend name");
            name.supportRichText = false;
            name.rectTransform.Place(new Vector2(0, 0.5f), Vector2.one, new Vector2(54, 0), new Vector2(-right, 0));
            SidUI.OneLine(name, Inner - 54 - right, PersonHeight / 2 + 2);
            var about = SidUI.Label(r, line, 15, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Friend line");
            about.supportRichText = false;
            about.rectTransform.Place(Vector2.zero, new Vector2(1, 0.5f), new Vector2(54, 0), new Vector2(-right, -1));
            SidUI.OneLine(about, Inner - 54 - right, PersonHeight / 2);
            if (!joinable) return;
            string code = f.code;
            // through the Play window, so the attempt's progress and any problem show there
            var join = SidUI.Button(r, "Join", () => { SidOnline.ShowPlay(); SidOnline.JoinByCode(code); }, SidUI.Style.Primary, 18, JoinWidth, 42);
            join.name = "Button Join " + f.name;
            ((RectTransform)join.transform).At(new Vector2(1, 0.5f), Vector2.zero, new Vector2(JoinWidth, 42));
            join.interactable = !SidOnline.InSession;
        }
    }
}
