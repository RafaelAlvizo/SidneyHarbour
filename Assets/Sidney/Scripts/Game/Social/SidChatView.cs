using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Chat on screen.  While you play, the newest lines sit at the bottom left and fade after a while; T opens
    /// the chat box: the whole conversation (click a name to mute, block or befriend that player), a line to type in,
    /// Enter to send, Esc to close.  Lines from players you muted or blocked are left out (SidChat.Shown).
    /// Message text is never read as rich text, so nobody can restyle the chat.</summary>
    public class SidChatView : MonoBehaviour
    {
        static SidChatView I;
        const int FeedLines = 6, BoxLines = 80;
        const float FeedSeconds = 14, FadeSeconds = 2;
        static readonly Color[] NameColors = { SidUI.Hex("#7FD8B4"), SidUI.Hex("#8FD0F0"), SidUI.Hex("#F7C96B"), SidUI.Hex("#F5A08E"), SidUI.Hex("#C9B4F2"), SidUI.Hex("#F59AB0") };

        RectTransform feed, list; ScrollRect scroll; InputField input; GameObject box;
        readonly List<(CanvasGroup group, float time)> feedRows = new List<(CanvasGroup, float)>();
        bool dirty = true;

        public static bool InputOpen => I && I.box;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => I = null;

        public static void Ensure()
        {
            if (I) { I.dirty = true; return; }
            if (!SidUI.RootRT) return;
            var root = SidUI.New("Chat", SidUI.RootRT); root.Fill();
            I = root.gameObject.AddComponent<SidChatView>();
            I.feed = SidUI.VStack(root, 6, 0, TextAnchor.LowerLeft);
            I.feed.name = "Chat feed";
            I.feed.At(Vector2.zero, new Vector2(34, 124), new Vector2(700, 330));
        }

        /// <summary>Online in bed (SidGame.WaitInBed): the feed goes over the dark screen too.</summary>
        public static void ToFront() { Ensure(); if (I) I.transform.SetAsLastSibling(); }

        public static void OpenInput()
        {
            Ensure();
            if (I && !I.box) I.Open();
        }

        static Color NameColor(SidChat.Line l)
        {
            if (l.kind == SidChat.Kind.Me) return SidUI.Hex("#FFE08A");
            int h = 0; foreach (char c in l.socialId ?? "") h = h * 31 + c;
            return NameColors[Mathf.Abs(h) % NameColors.Length];
        }

        void LateUpdate()
        {
            var g = SidGame.I;
            bool play = g && g.Started && (g.Mode == SidGame.GameMode.Play || g.Mode == SidGame.GameMode.Phone || g.InBed);
            bool showFeed = play && !box;
            if (feed.gameObject.activeSelf != showFeed) feed.gameObject.SetActive(showFeed);
            if (dirty) { dirty = false; BuildFeed(); if (box) BuildList(); }
            if (!showFeed) return;
            for (int i = feedRows.Count - 1; i >= 0; i--)
            {
                var (group, time) = feedRows[i];
                if (!group) { feedRows.RemoveAt(i); continue; }
                float age = Time.unscaledTime - time;
                group.alpha = Mathf.Clamp01((FeedSeconds - age) / FadeSeconds);
                if (age > FeedSeconds && group.gameObject.activeSelf) group.gameObject.SetActive(false);
            }
        }

        // ------------------------------------------------------------ the feed (while playing)
        void BuildFeed()
        {
            SidUI.Clear(feed); feedRows.Clear();
            var lines = SidChat.Lines; var shown = new List<SidChat.Line>();
            for (int i = lines.Count - 1; i >= 0 && shown.Count < FeedLines; i--)
            {
                if (Time.unscaledTime - lines[i].time > FeedSeconds) break;
                if (SidChat.Shown(lines[i])) shown.Insert(0, lines[i]);
            }
            foreach (var l in shown)
            {
                var row = Row(feed, l, false, new Color(0.17f, 0.14f, 0.13f, 0.62f));
                feedRows.Add((row.gameObject.AddComponent<CanvasGroup>(), l.time));
            }
        }

        /// <summary>One line: the name (a button in the chat box) and the message beside it, wrapping under itself.</summary>
        RectTransform Row(Transform parent, SidChat.Line l, bool clickable, Color bg)
        {
            var panel = SidUI.Panel(parent, bg, SidUI.Round, "Chat line"); panel.raycastTarget = false;
            var row = (RectTransform)panel.transform;
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(14, 14, 6, 6); h.spacing = 8; h.childAlignment = TextAnchor.UpperLeft;
            h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
            var light = bg.a > 0.5f && bg.r < 0.5f;     // dark feed panel vs. the paper chat box
            if (l.kind == SidChat.Kind.Note)
            {
                var note = SidUI.Label(row, l.text, 19, SidUI.Body, light ? new Color(1, 1, 1, 0.8f) : SidUI.InkSoft, TextAnchor.UpperLeft, "Chat note");
                note.supportRichText = false; note.fontStyle = FontStyle.Italic;
                note.rectTransform.Flex(1);
                return row;
            }
            var nameColor = light ? NameColor(l) : Color.Lerp(NameColor(l), SidUI.Ink, 0.55f);
            var name = SidUI.Label(row, l.name.Replace('\n', ' ') + ":", 20, SidUI.Heavy, nameColor, TextAnchor.UpperLeft, "Chat name");
            name.supportRichText = false; name.horizontalOverflow = HorizontalWrapMode.Overflow;
            var who = l.from;
            if (clickable && l.kind == SidChat.Kind.Player && who)
            {
                name.raycastTarget = true;
                var b = name.gameObject.AddComponent<Button>(); b.targetGraphic = name;
                b.onClick.AddListener(() => { SidAudio.Click(); SidSocial.ShowCard(who); });
                name.gameObject.AddComponent<SidHover>();
            }
            var text = SidUI.Label(row, l.text, 20, SidUI.Body, light ? Color.white : SidUI.Ink, TextAnchor.UpperLeft, "Chat text");
            text.supportRichText = false;
            text.rectTransform.Flex(1);
            text.GetComponent<LayoutElement>().minWidth = 120;
            return row;
        }

        // ------------------------------------------------------------ the chat box (T)
        void Open()
        {
            var g = SidGame.I; if (!g || !g.Started) return;
            var dim = SidUI.New("Chat box", SidUI.RootRT); dim.Fill();
            box = dim.gameObject;
            var catcher = box.AddComponent<Image>(); catcher.color = new Color(0, 0, 0, 0.12f);   // clicks outside don't reach the world
            var card = SidUI.Panel(dim, SidUI.Paper, SidUI.RoundLg, "Card", true);
            var cr = ((RectTransform)card.transform).At(Vector2.zero, new Vector2(34, 124), new Vector2(780, 520));
            var title = SidUI.Label(cr, "Chat", 30, SidUI.Title, SidUI.Ink, TextAnchor.MiddleLeft, "Title");
            title.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(26, -62), new Vector2(-300, -10));
            var people = SidUI.Button(cr, "People · P", SidPeople.Open, SidUI.Style.Secondary, 19, 170, 46);
            ((RectTransform)people.transform).At(new Vector2(1, 1), new Vector2(-86, -12), new Vector2(170, 46));
            var x = SidUI.CloseButton(cr, SidWindows.CloseTop, 46); ((RectTransform)x.transform).At(new Vector2(1, 1), new Vector2(-16, -12), new Vector2(46, 46));
            var view = SidUI.Scroll(cr, out list); view.Place(Vector2.zero, Vector2.one, new Vector2(18, 86), new Vector2(-18, -70));
            scroll = view.GetComponent<ScrollRect>();
            var v = list.gameObject.AddComponent<VerticalLayoutGroup>(); v.spacing = 6; v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            v.padding = new RectOffset(0, 8, 4, 4);
            SidUI.Fit(list);
            // the line to type in
            var field = SidUI.Panel(cr, Color.white, SidUI.Pill, "Field Chat");
            ((RectTransform)field.transform).Place(Vector2.zero, new Vector2(1, 0), new Vector2(18, 18), new Vector2(-150, 74));
            input = field.gameObject.AddComponent<InputField>();
            var it = SidUI.Label(field.transform, "", 22, SidUI.Bold, SidUI.Ink); it.rectTransform.Fill(18);
            var hint = !SidChatCommands.Available ? "Say something to everyone in town..."
                : SidOnline.InSession ? "Say something to everyone, or /help for admin commands" : "Type an admin command, e.g. /weather sunny (/help lists them)";
            var ph = SidUI.Label(field.transform, hint, 21, SidUI.Body, new Color(0.6f, 0.55f, 0.5f)); ph.rectTransform.Fill(18);
            it.supportRichText = false; it.horizontalOverflow = ph.horizontalOverflow = HorizontalWrapMode.Overflow;
            input.textComponent = it; input.placeholder = ph; input.characterLimit = SidChat.MaxLength; input.lineType = InputField.LineType.SingleLine;
            input.onEndEdit.AddListener(Submitted);
            var send = SidUI.Button(cr, "Send", () => Submit(input.text), SidUI.Style.Primary, 21, 116, 56);
            ((RectTransform)send.transform).At(new Vector2(1, 0), new Vector2(-18, 18), new Vector2(116, 56));
            SidWindows.Push(box, () => { box = null; list = null; input = null; scroll = null; dirty = true; });
            BuildList();
            input.ActivateInputField();
            SidAudio.Play("ui_open", 0.4f, true);
        }

        void Submitted(string text)
        {
            // onEndEdit also fires when the field merely loses focus: only Enter sends
            if (!Input.GetKeyDown(KeyCode.Return) && !Input.GetKeyDown(KeyCode.KeypadEnter)) return;
            Submit(text);
        }

        void Submit(string text)
        {
            if (!box) return;
            if (SidChatCommands.IsCommand(text))
            {
                // commands stay on this computer: the answer appears as a note (the box stays open for /help)
                if (SidChatCommands.Run(text)) { input.text = ""; input.ActivateInputField(); } else SidWindows.CloseTop();
                return;
            }
            if (!SidOnline.InSession)
            {
                if (SidChatCommands.Available && !string.IsNullOrWhiteSpace(text)) { SidChat.Note("Nobody else is in your town: only commands work here. Type /help."); input.text = ""; input.ActivateInputField(); return; }
                SidWindows.CloseTop(); return;
            }
            if (SidChat.Send(text)) { SidWindows.CloseTop(); return; }
            input.text = ""; input.ActivateInputField();
        }

        void BuildList()
        {
            if (!list) return;
            SidUI.Clear(list);
            var lines = SidChat.Lines; int first = Mathf.Max(0, lines.Count - BoxLines), shown = 0;
            for (int i = first; i < lines.Count; i++)
            {
                if (!SidChat.Shown(lines[i])) continue;
                Row(list, lines[i], true, lines[i].kind == SidChat.Kind.Me ? SidUI.Hex("#FFF1C9") : SidUI.Cream);
                shown++;
            }
            if (shown == 0) SidUI.Label(list, SidOnline.InSession ? "No messages yet. Say hello!" : SidChatCommands.Available ? "Admin commands: type /help." : "Chat works during online sessions.", 21, SidUI.Body, SidUI.InkSoft, TextAnchor.MiddleCenter).rectTransform.Size(0, 80);
            Canvas.ForceUpdateCanvases();
            if (scroll) scroll.verticalNormalizedPosition = 0;
        }

        void OnEnable() { SidChat.Changed += MarkDirty; SidSocial.Changed += MarkDirty; }
        void OnDisable() { SidChat.Changed -= MarkDirty; SidSocial.Changed -= MarkDirty; }
        void MarkDirty() => dirty = true;
    }
}
