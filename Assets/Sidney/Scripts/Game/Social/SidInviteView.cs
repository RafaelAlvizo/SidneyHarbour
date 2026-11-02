using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Town invitations on screen (SidInvites): the banner for the newest invitation (on the right under the
    /// minimap in town, bottom right on the title screen) with Join / Decline / Later, or "Y to answer" while the mouse
    /// steers the camera; the invitation window (Y); and Invite friends (Tab, People &amp; friends), where you choose
    /// friends to invite to the town you're in.</summary>
    public class SidInviteView : MonoBehaviour
    {
        const float Width = 520, Pad = 20;
        RectTransform banner;
        Text expires;
        string shown;
        bool dirty = true;
        float tick;

        void OnEnable() { SidInvites.Changed += MarkDirty; SidFriends.Changed += MarkDirty; }
        void OnDisable() { SidInvites.Changed -= MarkDirty; SidFriends.Changed -= MarkDirty; }
        void MarkDirty() => dirty = true;

        static bool Steering => SidGame.I && SidGame.I.CanUseGameplayInput && Cursor.lockState == CursorLockMode.Locked;

        void Start() { var dir = SidSave.Arg("-sidneyInviteAudit"); if (!string.IsNullOrEmpty(dir)) StartCoroutine(Audit(System.IO.Path.GetFullPath(dir))); }

        /// <summary>-sidneyInviteAudit DIR: screenshots of the banner and the invitation window on the title screen, with a
        /// sample invitation (nothing is sent), then quit.  For reviewing the layout.</summary>
        System.Collections.IEnumerator Audit(string dir)
        {
            auditing = true;
            System.IO.Directory.CreateDirectory(dir);
            while (!SidGame.I || !SidUI.Root) yield return null;
            yield return new WaitForSecondsRealtime(6);
            var sample = new SidInvites.Invite { from = "audit", name = "Mia", code = "BJ8MHQ", access = "private", players = 3, capacity = 8, id = "audit", at = SidFriendsClient.NowMs - 90000 };
            Build(sample);
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "invite-banner-title.png"));
            yield return new WaitForSecondsRealtime(1);
            if (banner) Destroy(banner.gameObject);
            Open(sample);
            yield return new WaitForSecondsRealtime(1.5f);
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, "invite-window.png"));
            yield return new WaitForSecondsRealtime(1);
            SidWindows.CloseAll();
            Application.Quit();
        }
        bool auditing;

        void Update()
        {
            if (!SidUI.Root || auditing) return;
            if (Time.unscaledTime >= tick) { tick = Time.unscaledTime + 1; dirty = true; }      // "expires in", and expiry itself
            if (!dirty) return;
            dirty = false;
            // a window has the screen to itself (People & friends and the Play window list invitations too)
            var inv = SidWindows.HasOpen ? null : SidInvites.Newest;
            string sig = inv == null ? "" : inv.id + "|" + SidInvites.AcceptingFrom + "|" + Steering + "|" + SidInvites.IncomingCount + "|" + InTown + "|" + SidInvites.SenderName(inv);
            if (sig == shown) { if (expires && inv != null) expires.text = SidInvites.ExpiresIn(inv); Position(); return; }
            shown = sig;
            if (banner) { banner.gameObject.SetActive(false); Destroy(banner.gameObject); banner = null; }
            if (inv != null) Build(inv);
        }

        static bool InTown => SidGame.I && SidGame.I.Started;

        /// <summary>Under the minimap in town; bottom right on the title (the friends card is top right there).</summary>
        void Position()
        {
            if (!banner) return;
            if (InTown) banner.At(new Vector2(1, 1), new Vector2(-40, -320), banner.sizeDelta);
            else banner.At(new Vector2(1, 0), new Vector2(-40, 96), banner.sizeDelta);
        }

        void Build(SidInvites.Invite inv)
        {
            string friend = SidInvites.SenderName(inv);
            bool checking = SidInvites.AcceptingFrom == inv.from, steering = Steering;
            int others = SidInvites.IncomingCount - 1;
            float height = Pad * 2 + 30 + 34 + 28 + 14 + 58 + (others > 0 ? 30 : 0);
            banner = SidUI.New("Invitation banner", SidUI.RootRT);
            banner.sizeDelta = new Vector2(Width, height);
            Position();
            banner.SetAsLastSibling();
            // the same cream card on a soft shadow as the title's Events and Friends activity cards
            var card = SidTitleEvents.Card(banner);
            var mono = SidUI.Monogram(card, friend, 64, SidUI.SoftTint(inv.from));
            ((RectTransform)mono.transform).At(new Vector2(0, 1), new Vector2(Pad, -Pad), new Vector2(64, 64));
            float left = Pad + 64 + 16, inner = Width - left - Pad;
            var head = SidUI.Label(card, "Town invitation", 16, SidUI.Heavy, SidUI.Sage, TextAnchor.MiddleLeft, "Invitation heading");
            head.rectTransform.At(new Vector2(0, 1), new Vector2(left, -Pad), new Vector2(inner * 0.5f, 30));
            expires = SidUI.Label(card, SidInvites.ExpiresIn(inv), 15, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleRight, "Invitation expires");
            expires.rectTransform.At(new Vector2(1, 1), new Vector2(-Pad, -Pad), new Vector2(inner * 0.5f, 30));
            var title = SidUI.Label(card, friend + " invited you to their town", 23, SidUI.Heavy, SidUI.Ink, TextAnchor.MiddleLeft, "Invitation title");
            title.supportRichText = false;
            title.rectTransform.At(new Vector2(0, 1), new Vector2(left, -Pad - 30), new Vector2(inner, 34));
            SidUI.OneLine(title, inner, 34);
            var about = SidUI.Label(card, SidInvites.Describe(inv), 18, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleLeft, "Invitation town");
            about.rectTransform.At(new Vector2(0, 1), new Vector2(left, -Pad - 64), new Vector2(inner, 28));
            SidUI.OneLine(about, inner, 28);
            var row = SidUI.HStack(card, 10, 0, TextAnchor.MiddleLeft);
            row.At(new Vector2(0, 1), new Vector2(Pad, -Pad - 64 - 28 - 14), new Vector2(Width - Pad * 2, 58));
            if (checking) SidUI.Label(row, "Checking " + friend + "'s town…", 20, SidUI.Bold, SidUI.Sea).rectTransform.Flex();
            else if (steering) SidUI.KeyHint(row, "Y", "Answer the invitation", 20).Flex();
            else
            {
                var join = SidUI.Button(row, "Join town", () => Accept(inv), SidUI.Style.Primary, 21, 0, 56); ((RectTransform)join.transform).Flex(1.4f);
                join.name = "Button Join invitation";
                var no = SidUI.Button(row, "Decline", () => SidInvites.Decline(inv), SidUI.Style.Secondary, 21, 0, 56); ((RectTransform)no.transform).Flex(1);
                no.name = "Button Decline invitation";
                var later = SidUI.Button(row, "Later", () => SidInvites.Dismiss(inv), SidUI.Style.Ghost, 21, 110, 56);
                later.name = "Button Later invitation";
            }
            if (others > 0)
            {
                var more = SidUI.Label(card, others == 1 ? "1 more invitation · P to see it" : others + " more invitations · P to see them", 16, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleLeft, "Invitation more");
                more.rectTransform.At(new Vector2(0, 0), new Vector2(Pad, Pad - 2), new Vector2(Width - Pad * 2, 26));
            }
        }

        // ------------------------------------------------------------ answering
        /// <summary>Join: straight in, or first a word that you'll leave the online town you're in.</summary>
        public static void Accept(SidInvites.Invite inv)
        {
            if (inv == null) return;
            string friend = SidInvites.SenderName(inv);
            if (SidOnline.InSession && SidOnline.Code != inv.code)
                SidWindows.Confirm("Join " + friend + "'s town?", "You'll leave the online town you're in now. Your save comes with you, as always.", "Leave and join", () => SidInvites.Accept(inv));
            else SidInvites.Accept(inv);
        }

        static GameObject window;

        /// <summary>Y: the newest invitation in a window, with Join, Decline and Later.  Nothing to answer: People &amp;
        /// friends, where invitations are listed.</summary>
        public static void Open() => Open(SidInvites.Incoming.FirstOrDefault());

        static void Open(SidInvites.Invite inv)
        {
            if (inv == null) { SidHUD.I?.Toast("No town invitations right now. Friends invite you from their town (Tab).", SidUI.Sea, 4); return; }
            if (window) return;
            string friend = SidInvites.SenderName(inv);
            var body = SidUI.Modal("Town invitation", out window, 860, SidInvites.IncomingCount > 1 ? 510 : 470, "From " + friend + " · " + SidInvites.ExpiresIn(inv), SidWindows.CloseTop);
            window.name = "Invitation window";
            SidWindows.Push(window, () => window = null);
            SidAudio.Play("ui_open", 0.5f, true);
            var col = SidUI.VStack(body, 14); col.Fill();
            var top = SidUI.HStack(col, 20); top.Size(0, 96);
            SidUI.Monogram(top, friend, 88, SidUI.SoftTint(inv.from));
            var text = SidUI.VStack(top, 4); text.Flex();
            var t = SidUI.Label(text, friend + " invited you to their town.", 28, SidUI.Heavy, SidUI.Ink); t.supportRichText = false; t.rectTransform.Size(0, 44);
            SidUI.Label(text, SidInvites.Describe(inv), 22, SidUI.Body, SidUI.InkSoft).rectTransform.Size(0, 34);
            var note = SidOnline.InSession && SidOnline.Code != inv.code ? "Joining takes you out of the online town you're in now."
                : "You'll arrive next to " + friend + ". No code needed. Your own save comes with you.";
            SidUI.Label(col, note, 21, SidUI.Body, SidOnline.InSession ? SidUI.Coral : SidUI.InkSoft, TextAnchor.UpperLeft).rectTransform.Size(0, 60);
            var others = SidInvites.IncomingCount - 1;
            if (others > 0) SidUI.Label(col, (others == 1 ? "1 more invitation" : others + " more invitations") + " in People & friends (P).", 19, SidUI.Bold, SidUI.InkSoft).rectTransform.Size(0, 30);
            var row = SidUI.HStack(body, 16, 0, TextAnchor.MiddleRight); row.Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 70));
            SidUI.Button(row, "Later", () => { SidInvites.Dismiss(inv); SidWindows.CloseTop(); }, SidUI.Style.Ghost, 23, 150, 62);
            SidUI.New("Gap", row).Flex(1);
            SidUI.Button(row, "Decline", () => { SidWindows.CloseTop(); SidInvites.Decline(inv); }, SidUI.Style.Secondary, 23, 200, 62);
            SidUI.Button(row, "Join " + friend + "'s town", () => { SidWindows.CloseTop(); Accept(inv); }, SidUI.Style.Primary, 23, 330, 62);
        }

        // ------------------------------------------------------------ the Play window's row
        /// <summary>The height the Play window keeps for <see cref="PlayRow"/> (only while there are invitations).</summary>
        internal static float PlayRowHeight => SidInvites.IncomingCount > 0 ? 64 + 14 : 0;

        /// <summary>In the Play window: the newest invitation with Join, kept up to date while the window is open.</summary>
        internal static void PlayRow(RectTransform col)
        {
            if (SidInvites.IncomingCount == 0) return;
            var card = SidUI.Panel(col, SidUI.Hex("#E7F5EE"), SidUI.RoundLg, "Invitation row");
            ((RectTransform)card.transform).Size(0, 64);
            card.gameObject.AddComponent<PlayInvite>().Build((RectTransform)card.transform);
        }

        sealed class PlayInvite : MonoBehaviour
        {
            RectTransform row; string shown; float tick;
            public void Build(RectTransform r) { row = r; Draw(); }
            void Update() { if (Time.unscaledTime >= tick) { tick = Time.unscaledTime + 0.5f; Draw(); } }

            void Draw()
            {
                var inv = SidInvites.Incoming.FirstOrDefault();
                string sig = inv == null ? "" : inv.id + SidInvites.AcceptingFrom + SidInvites.ExpiresIn(inv) + SidInvites.IncomingCount;
                if (sig == shown) return;
                shown = sig;
                SidUI.Clear(row);
                gameObject.SetActive(inv != null);
                if (inv == null) return;
                string friend = SidInvites.SenderName(inv);
                var line = SidUI.HStack(row, 14, 0, TextAnchor.MiddleLeft); line.Fill(6);
                SidUI.Monogram(line, friend, 46, SidUI.SoftTint(inv.from));
                int more = SidInvites.IncomingCount - 1;
                var t = SidUI.Label(line, "<b>" + friend + "</b> invited you to their town · " + SidInvites.Describe(inv) + " · " + SidInvites.ExpiresIn(inv) + (more > 0 ? " · +" + more + " more in People" : ""), 19, SidUI.Body, SidUI.Ink);
                t.rectTransform.Flex();
                SidUI.OneLine(t, 640, 52);
                bool checking = SidInvites.AcceptingFrom == inv.from;
                var join = SidUI.Button(line, checking ? "Checking…" : "Join " + friend, () => Accept(inv), SidUI.Style.Primary, 20, 220, 52);
                join.name = "Button Join invitation"; join.interactable = !checking && !SidOnline.Busy;
                var no = SidUI.Button(line, "Decline", () => SidInvites.Decline(inv), SidUI.Style.Secondary, 20, 140, 52);
                no.interactable = !checking;
            }
        }

        // ------------------------------------------------------------ Invite friends
        /// <summary>Choose friends to invite to the town you're in.</summary>
        public static void OpenPicker()
        {
            if (!SidInvites.CanInvite(out var why)) { SidHUD.I?.Toast(why, SidUI.Coral, 5); return; }
            var body = SidUI.Modal("Invite friends", out var root, 1080, 860, Subtitle(), SidWindows.CloseTop);
            root.name = "Invite friends window";
            SidWindows.Track(root);
            SidAudio.Play("ui_open", 0.5f, true);
            root.AddComponent<Picker>().Build(body);
            SidFriends.Refresh();
        }

        static string Subtitle() => (SidOnline.IsPublic ? "To your public town" : "To your private town") + " · " + SidOnline.PlayerCount + " of " + SidOnline.MaxPlayers + " here · no code needed";

        /// <summary>The Invite friends window's list: redrawn when friends, presence or invitations change, keeping what
        /// you've ticked.</summary>
        sealed class Picker : MonoBehaviour
        {
            readonly HashSet<string> chosen = new HashSet<string>();
            RectTransform body; bool dirty; float tick; string shown;

            void OnEnable() { SidInvites.Changed += MarkDirty; SidFriends.Changed += MarkDirty; }
            void OnDisable() { SidInvites.Changed -= MarkDirty; SidFriends.Changed -= MarkDirty; }
            void MarkDirty() => dirty = true;

            public void Build(RectTransform into) { body = into; Draw(); }

            void Update()
            {
                if (Time.unscaledTime >= tick) { tick = Time.unscaledTime + 1; if (Signature() != shown) dirty = true; }
                if (dirty) { dirty = false; Draw(); }
            }

            static string Signature() => SidOnline.PlayerCount + "/" + SidInvites.Room + "/" + string.Join(",", SidFriends.Friends.Select(f => f.uid + f.online + SidInvites.InTown(f.uid) + (SidInvites.SentTo(f.uid) != null ? SidInvites.ExpiresIn(SidInvites.SentTo(f.uid)) : "")));

            void Draw()
            {
                if (!body) return;
                shown = Signature();
                SidUI.Clear(body);
                if (!SidInvites.CanInvite(out var why)) { SidUI.Label(body, why, 23, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter).rectTransform.Fill(); return; }
                var sub = transform.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "Subtitle"); if (sub) sub.text = Subtitle();
                var friends = SidFriends.Friends.ToList();
                chosen.RemoveWhere(uid => !friends.Any(f => f.uid == uid && Selectable(f)));
                int room = SidInvites.Room, waiting = SidInvites.WaitingCount;
                var col = SidUI.VStack(body, 12); col.Place(Vector2.zero, Vector2.one, new Vector2(0, 90), Vector2.zero);
                string roomLine = room == 0 ? (waiting > 0 ? "No room for more invitations until the friends you invited answer." : "Your town is full.")
                    : "Room for " + room + " more" + (waiting > 0 ? " · " + waiting + (waiting == 1 ? " invitation" : " invitations") + " waiting for an answer" : "") + " · invitations last " + SidInvites.LifetimeMs / 60000 + " minutes";
                SidUI.Label(col, roomLine, 21, SidUI.Heavy, room == 0 ? SidUI.Coral : SidUI.Sage).rectTransform.Size(0, 34);
                var view = SidUI.Scroll(col, out var list); view.Size(0, 400).Flex(1, 1);
                var v = list.gameObject.AddComponent<VerticalLayoutGroup>(); v.spacing = 12; v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
                v.padding = new RectOffset(0, 12, 0, 8);
                SidUI.Fit(list);
                if (!SidFriends.Loaded) SidUI.Label(list, "Loading your friends...", 23, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter).rectTransform.Size(0, 140);
                else if (friends.Count == 0) SidUI.Label(list, "No friends yet. Add players you meet in town, or find them by nametag in People & friends (P).", 23, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter).rectTransform.Size(0, 140);
                foreach (var f in friends.OrderByDescending(Selectable).ThenByDescending(f => f.online).ThenBy(f => f.name, System.StringComparer.OrdinalIgnoreCase)) Row(list, f, room);
                // the footer: how many are chosen, and send
                var foot = SidUI.HStack(body, 16, 0, TextAnchor.MiddleRight); foot.Place(Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, 70));
                SidUI.Label(foot, chosen.Count == 0 ? "Choose the friends to invite." : chosen.Count + (chosen.Count == 1 ? " friend chosen" : " friends chosen"), 21, SidUI.Body, SidUI.InkSoft).rectTransform.Flex();
                SidUI.Button(foot, "Close", SidWindows.CloseTop, SidUI.Style.Secondary, 23, 180, 62);
                var send = SidUI.Button(foot, chosen.Count > 1 ? "Send " + chosen.Count + " invitations" : "Send invitation", Send, SidUI.Style.Primary, 23, 320, 62);
                send.name = "Button Send invitations";
                send.interactable = chosen.Count > 0 && chosen.Count <= room;
            }

            static bool Selectable(SidFriends.Person f) => f.online && !SidInvites.InTown(f.uid) && SidInvites.SentTo(f.uid) == null;

            void Row(Transform list, SidFriends.Person f, int room)
            {
                var who = f;
                var invited = SidInvites.SentTo(f.uid);
                bool here = SidInvites.InTown(f.uid), pick = chosen.Contains(f.uid);
                string line = here ? "In this town with you" : invited != null ? "Invited · " + SidInvites.ExpiresIn(invited)
                    : !f.online ? "Offline · invitations reach friends who are playing" : string.IsNullOrEmpty(f.where) ? "Online" : f.where;
                var card = SidUI.Panel(list, pick ? SidUI.Hex("#E7F5EE") : SidUI.Cream, SidUI.RoundLg, "Friend " + f.name);
                var r = (RectTransform)card.transform; r.Size(0, 96);
                var mono = SidUI.Monogram(r, f.name, 66, SidUI.SoftTint(f.uid));
                ((RectTransform)mono.transform).At(new Vector2(0, 0.5f), new Vector2(18, 0), new Vector2(66, 66));
                var dot = SidUI.Icon(mono.transform, SidUI.Circle, f.online ? SidUI.Sage : SidUI.Hex("#BDB2A6"), 20);
                ((RectTransform)dot.transform).At(new Vector2(1, 0), new Vector2(2, -2), new Vector2(20, 20));
                dot.gameObject.AddComponent<Outline>().effectColor = Color.white;
                var n = SidUI.Label(r, f.name, 25, SidUI.Heavy, SidUI.Ink, TextAnchor.LowerLeft, "Friend name");
                n.supportRichText = false; n.horizontalOverflow = HorizontalWrapMode.Overflow;
                n.rectTransform.Place(new Vector2(0, 0.5f), new Vector2(0.6f, 1), new Vector2(100, 0), new Vector2(0, -12));
                var l = SidUI.Label(r, line, 19, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Friend line");
                l.supportRichText = false;
                l.rectTransform.Place(Vector2.zero, new Vector2(0.6f, 0.5f), new Vector2(100, 6), new Vector2(0, -4));
                var buttons = SidUI.HStack(r, 10, 0, TextAnchor.MiddleRight);
                buttons.Place(new Vector2(0.6f, 0), Vector2.one, Vector2.zero, new Vector2(-18, 0));
                if (invited != null) SidUI.Button(buttons, "Take back", () => SidInvites.Withdraw(who.uid), SidUI.Style.Secondary, 20, 170, 54);
                else if (Selectable(f))
                {
                    var b = SidUI.Button(buttons, pick ? "Chosen" : "Choose", () => { if (!chosen.Remove(who.uid)) chosen.Add(who.uid); Draw(); }, SidUI.Style.Secondary, 20, 150, 54);
                    SidUI.SetChoice(b, pick);
                    b.interactable = pick || chosen.Count < room;
                }
            }

            void Send()
            {
                var pick = SidFriends.Friends.Where(f => chosen.Contains(f.uid)).ToList();
                SidInvites.Send(pick, err => { if (err == null) chosen.Clear(); if (this) Draw(); });
            }
        }
    }
}
