using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The team's chat, wherever the team is (SidMystery keeps the lines; the host passes them on to the team
    /// only).  It is part of every club screen, so nobody has to leave a puzzle to talk:
    /// <list type="bullet">
    /// <item>a strip at the top of the screen with the team's faces (who is done, who is away) and a Chat button;</item>
    /// <item>what a teammate says, and what happens on the case (a clue found), pops up under their face for a few
    /// seconds, so it is seen without opening anything;</item>
    /// <item>the Chat button (or T, or Enter) slides the chat open on the right, over the screen, which stays in use
    /// underneath: the conversation, six quick lines for the moment, and a line to type in.  Esc closes it.</item>
    /// </list>
    /// Out in town T opens the same chat as a small window of its own, and the lines also show in the town's chat feed
    /// and over the speaker's head.  The strip and the chat live on a layer of the screen that a redraw of the puzzle
    /// underneath does not touch, so typing is never interrupted.
    /// A quiet way out of the case lives here too, since this is the one thing every club screen shares: a small
    /// "Quit" beside the Chat button and "Quit the case" under the chat's typing line.  Both ask first.</summary>
    public sealed class MysChat : MonoBehaviour
    {
        const float W = MysScreen.W, H = MysScreen.H;
        const float DW = 520, DH = 650, DX = W - 30 - DW, DY = 108;       // the open chat
        const float ListY = 72, ListH = 326, QuickY = 408, FieldY = 548, QuitY = 610;

        static MysChat current;            // on the open club screen, or the window in town
        static GameObject window;          // the chat as a window of its own (T in town)
        static bool open;                  // stays open from one club screen to the next
        static string draft = "";
        static bool typing;                // ... and still being typed in

        /// <summary>The chat is open in front of the player (nothing counts as unread).</summary>
        public static bool Reading => open && current && current.drawer;

        RectTransform stage, strip, drawer, list, bubble, confirm; ScrollRect scroll; InputField input;
        bool standalone; string stripKey; Func<bool> esc;
        readonly Dictionary<string, float> faceX = new Dictionary<string, float>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { current = null; window = null; open = false; draft = ""; typing = false; }

        // ------------------------------------------------------------------------------------------------ quitting the case
        /// <summary>A case is on, so there is one to quit (the lobby has its own Leave button, a solved case its
        /// Return to town).</summary>
        public static bool CanQuit { get { var t = SidMystery.Team; return t != null && t.Phase > MysPhase.Lobby && t.Phase < MysPhase.Complete; } }
        /// <summary>"Quit the case?" is being asked.</summary>
        public static bool Asking => current && current.confirm;
        /// <summary>Ask whether to quit the case (from anywhere: out in town the chat window opens for it).</summary>
        public static void AskQuit() { if (!current) Open(); if (current) current.Ask(); }
        /// <summary>The answer was Quit.</summary>
        public static void ConfirmQuit() { if (current && current.confirm) current.Quit(); }

        void Ask()
        {
            if (confirm || !CanQuit) return;
            confirm = ArcUI.Box(stage, "Quit the case?", 0, 0, W, H);
            ArcUI.Panel(confirm, new Color(0.09f, 0.07f, 0.06f, 0.45f), 0, 0, W, H, SidUI.RoundLg, "Dim");
            ArcUI.Hit(confirm, Stay, 0, 0, W, H, "Outside");          // a click outside: keep playing
            const float CW = 640, CH = 290;
            var card = ArcUI.Box(confirm, "Card", (W - CW) / 2, (H - CH) / 2 - 20, CW, CH);
            ArcUI.Shadow(card, 0, 0, CW, CH, 0.4f, 22);
            ArcUI.Panel(card, MysUI.Tan, -4, -4, CW + 8, CH + 8, SidUI.RoundLg, "Edge");
            ArcUI.Panel(card, MysUI.Cream, 0, 0, CW, CH, SidUI.RoundLg, "Face").raycastTarget = true;
            ArcUI.Txt(card, "Quit the case?", 36, ArcUI.Display, MysUI.Navy, TextAnchor.MiddleCenter, 20, 26, CW - 40, 52);
            var t = SidMystery.Team;
            bool others = t != null && t.members.Any(m => m.key != SidMystery.MyKey);
            ArcUI.Txt(card, others ? "Your team keeps playing. Your lead waits until a teammate takes it over." : "You are the only one on the team: the case ends here.", 23, ArcUI.Body, MysUI.Ink, TextAnchor.MiddleCenter, 44, 86, CW - 88, 84);
            ArcUI.Btn(card, "Quit", Quit, ArcUI.Look.Cream, 30, CH - 98, 190, 68, 24);
            ArcUI.Btn(card, "Keep playing", Stay, ArcUI.Look.Sage, 240, CH - 98, CW - 270, 68, 26);
            ArcFx.Pop(card, 0.2f);
            SidAudio.Play("ui_open", 0.3f, true);
        }

        void Stay() { if (confirm) Destroy(confirm.gameObject); confirm = null; }

        void Quit()
        {
            Stay();
            SidMystery.Request(MysOp.Leave);
            SidHUD.I?.Toast("You left the case.", SidUI.Sea, 3);
            if (standalone) Shut(); else MysScreen.CloseTop();
        }

        // ------------------------------------------------------------------------------------------------ where it lives
        /// <summary>A club screen opened: the chat is part of it.</summary>
        public static void Attach(MysScreen s)
        {
            if (!s.Dock) return;
            var c = s.Dock.gameObject.AddComponent<MysChat>();
            c.stage = s.Dock;
        }

        /// <summary>The last club screen closed: next time the chat starts shut.</summary>
        public static void ScreensClosed() { open = false; }

        /// <summary>T: the team's chat.  On a club screen its own chat slides open; in town it is a small window.</summary>
        public static void Open()
        {
            if (SidMystery.Team == null) return;
            if (current && !current.standalone) { current.OpenDrawer(true); return; }
            if (window) return;
            var g = SidGame.I; if (!g || !g.Started || !SidUI.RootRT) return;
            var root = SidUI.New("Mystery team chat", SidUI.RootRT); root.Fill();
            window = root.gameObject;
            var catcher = window.AddComponent<Image>(); catcher.color = new Color(0, 0, 0, 0.12f);          // clicks outside close it
            var away = window.AddComponent<Button>(); away.transition = Selectable.Transition.None; away.onClick.AddListener(() => { if (SidWindows.IsTop(window)) SidWindows.CloseTop(); });
            var st = ArcFit.Make(root, new Vector2(W, H), "Dock", 1.25f);
            var c = st.gameObject.AddComponent<MysChat>(); c.stage = st; c.standalone = true;
            SidWindows.Push(window, () => { window = null; open = false; });
            c.OpenDrawer(true);
            SidAudio.Play("ui_open", 0.4f, true);
        }

        /// <summary>Shut the chat (the strip of faces stays).</summary>
        public static void Close()
        {
            if (window) { CloseWindow(); return; }
            if (current && current.drawer) current.CloseDrawer();
        }

        /// <summary>A club screen is about to open: the window in town makes way for it.</summary>
        public static void CloseWindow()
        {
            if (!window) return;
            if (SidWindows.IsTop(window)) SidWindows.CloseTop();
            else { Destroy(window); window = null; open = false; }
        }

        void OnEnable()
        {
            current = this;
            SidMystery.Changed += Changed; SidMystery.Chatted += Heard; SidMystery.Noted += Noted;
            esc = Escape; SidGame.EscapeHandlers.Add(esc);
        }

        void OnDisable()
        {
            SidMystery.Changed -= Changed; SidMystery.Chatted -= Heard; SidMystery.Noted -= Noted;
            SidGame.EscapeHandlers.Remove(esc);
            if (input) { draft = input.text; typing = input.isFocused; }
            if (current == this) current = null;
        }

        void Start()
        {
            Refresh();
            if (open && SidMystery.Team != null) { OpenDrawer(typing); if (typing && input) input.MoveTextEnd(false); }
            typing = false;
        }

        void Changed() { if (this) Refresh(); }

        /// <summary>Esc closes the chat first, then (another press) the screen under it.</summary>
        bool Escape()
        {
            if (current == this && confirm) { Stay(); return true; }
            if (current != this || !drawer || standalone) return false;
            CloseDrawer();
            return true;
        }

        void Update()
        {
            if (current != this || drawer || standalone || SidMystery.Team == null) return;
            // T or Enter opens the chat (nothing else on a club screen is typed)
            var focus = UnityEngine.EventSystems.EventSystem.current ? UnityEngine.EventSystems.EventSystem.current.currentSelectedGameObject : null;
            if (focus && focus.GetComponent<InputField>()) return;
            if (Input.GetKeyDown(KeyCode.T) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) OpenDrawer(true);
        }

        // ------------------------------------------------------------------------------------------------ the strip
        static bool Done(MysTeam t, MysMember m)
        {
            if (t.Phase == MysPhase.Lobby) return m.ready;
            if (m.roles == 0) return false;
            if (t.Phase == MysPhase.Board) return m.agree;
            return MysRoles.Order.Where(r => MysRoles.Has(m.roles, r)).All(r => t.Phase == MysPhase.Recover ? MysRoles.Has(t.checks, r) : MysRoles.Has(t.clues, r) || t.Phase > MysPhase.Investigate);
        }

        static Color Ring(MysMember m) => m.roles == 0 ? MysUI.Tan : MysRoles.Tint(MysRoles.Order.First(r => MysRoles.Has(m.roles, r)));

        /// <summary>The team at the top of the screen, between the club's name and the steps: a face each, a tick on
        /// those who have done their part, and the Chat button with what is unread.</summary>
        void Refresh()
        {
            var t = SidMystery.Team;
            if (confirm && !CanQuit) Stay();
            if (t == null) { if (drawer) { if (standalone) { if (SidWindows.IsTop(window)) SidWindows.CloseTop(); } else CloseDrawer(); } }
            string key = t == null || standalone ? "" : t.id + "|" + t.revision + "|" + t.phase + "|" + SidMystery.Unread + "|" + (drawer ? 1 : 0);
            if (key == stripKey) return;
            stripKey = key;
            if (strip) Destroy(strip.gameObject);
            faceX.Clear();
            if (t == null || standalone) return;
            int n = t.members.Count; bool quit = CanQuit;
            float bx = 20 + n * 64 + 6;
            float w = bx + 170 + (quit ? 76 : 14);
            float x0 = 590 + (530 - w) / 2f;
            strip = ArcUI.Box(stage, "Team strip", x0, 20, w, 72);
            strip.SetAsFirstSibling();            // under the open chat and the bubbles
            MysUI.Pill(strip, 0, 0, w, 72, MysUI.Cream, MysUI.Tan, "Team");
            for (int i = 0; i < n; i++)
            {
                var m = t.members[i];
                float cx = 20 + 28 + i * 64;
                var face = MysUI.Avatar(strip, m, Ring(m), cx, 36, 56);
                if (!m.connected) face.gameObject.AddComponent<CanvasGroup>().alpha = 0.45f;
                else if (Done(t, m))
                {
                    var tick = ArcUI.Panel(strip, Color.white, cx + 8, 40, 26, 26, SidUI.Circle, "Done");
                    var g = ArcUI.Panel(tick.transform, MysUI.Good, 3, 3, 20, 20, SidUI.Circle, "Tick"); ArcUI.Icon(g.transform, "check", Color.white, 10, 10, 14);
                }
                faceX[m.key] = x0 + cx;
            }
            var b = ArcUI.Btn(strip, "Chat", Toggle, drawer ? ArcUI.Look.Sage : ArcUI.Look.Cream, bx, 9, 170, 54, 24);
            var cap = ArcUI.Panel(b.transform, drawer ? ArcUI.A(Color.white, 0.3f) : SidUI.Hex("#F1E3C8"), 170 - 46, 11, 30, 28, SidUI.Round, "Key");
            ArcUI.Txt(cap.transform, "T", 17, SidUI.Heavy, drawer ? Color.white : SidUI.Ink, TextAnchor.MiddleCenter, 0, 0, 30, 28);
            Speech(b.transform, 30, 26, drawer ? Color.white : MysUI.Navy);
            if (quit) QuitLink(strip, "Quit", bx + 170 + 2, 9, 68, 54, 18);
            if (SidMystery.Unread > 0 && !drawer)
            {
                var dot = ArcUI.Panel(strip, MysUI.Bad, bx + 144, -4, 34, 34, SidUI.Circle, "Unread");
                var o = dot.gameObject.AddComponent<Outline>(); o.effectColor = Color.white; o.effectDistance = new Vector2(2, -2);
                ArcUI.Txt(dot.transform, Mathf.Min(9, SidMystery.Unread).ToString(), 20, SidUI.Heavy, Color.white, TextAnchor.MiddleCenter, 0, 0, 34, 34);
                ArcFx.Pulse(dot, 0.08f, 4f);
            }
        }

        /// <summary>The quiet way out: small grey words, no button face.</summary>
        void QuitLink(Transform parent, string words, float x, float y, float w, float h, int size)
        {
            var q = ArcUI.Hit(parent, Ask, x, y, w, h, "Quit");
            ArcUI.Txt(q.transform, words, size, SidUI.Bold, ArcUI.A(MysUI.InkSoft, 0.85f), TextAnchor.MiddleCenter, 0, 0, w, h);
            q.gameObject.AddComponent<SidHover>();
        }

        /// <summary>A little speech bubble, drawn (there is no such icon in the set).</summary>
        static void Speech(Transform parent, float cx, float cy, Color c)
        {
            var b = ArcUI.Panel(parent, c, 0, 0, 30, 22, SidUI.Round, "Speech"); b.rectTransform.CC(cx, cy - 2, 30, 22);
            var tail = ArcUI.Img(parent, SidMini.Triangle(), c, 0, 0, 12, 12); tail.rectTransform.CC(cx - 6, cy + 10, 12, 12); tail.rectTransform.localEulerAngles = new Vector3(0, 0, 180);
            for (int i = 0; i < 3; i++) ArcUI.Panel(b.transform, c == Color.white ? MysUI.Good : Color.white, 6 + i * 7, 9, 4, 4, SidUI.Circle, "Dot");
        }

        void Toggle() { if (drawer) CloseDrawer(); else OpenDrawer(true); }

        // ------------------------------------------------------------------------------------------------ what was just said
        void Heard(SidMystery.ChatLine line)
        {
            if (!this || current != this) return;
            if (drawer) { Row(line); Bottom(); SidMystery.ReadAll(); return; }
            if (standalone) return;
            // (a note about the case with nobody's name on it is something the screen itself is showing)
            if (!line.note || !string.IsNullOrEmpty(line.key)) Pop(line);
            stripKey = null; Refresh();
        }

        void Noted(MysNote kind, string who, string text, int arg, bool mine)
        {
            // the host turned a line down (too fast): said in the chat itself
            if (!this || current != this || !drawer || kind != 0 || arg != -1 || string.IsNullOrEmpty(text) || !text.StartsWith("Slow down", StringComparison.Ordinal)) return;
            Row(new SidMystery.ChatLine { text = text, note = true }); Bottom();
        }

        /// <summary>The line under its speaker's face for a few seconds (a note about the case: under the middle).</summary>
        void Pop(SidMystery.ChatLine line)
        {
            if (bubble) Destroy(bubble.gameObject);
            var t = SidMystery.Team; var m = t?.Member(line.key);
            string text = line.note ? line.text : line.who + ": " + line.text;
            if (text.Length > 96) text = text.Substring(0, 94) + "…";
            float w = Mathf.Clamp(text.Length * 13.5f + 64, 220, 620), h = text.Length * 13.5f + 64 > 620 ? 88 : 56;
            float cx = faceX.TryGetValue(line.key ?? "", out var fx) ? fx : 590 + 265;
            float x = Mathf.Clamp(cx - w / 2f, 20, W - 20 - w);
            bubble = ArcUI.Box(stage, "Said", x, 104, w, h);
            var tint = line.note || m == null ? MysUI.Good : Ring(m);
            ArcUI.Shadow(bubble, 0, 0, w, h, 0.25f, 12);
            var tail = ArcUI.Img(bubble, SidMini.Triangle(), tint, 0, 0, 26, 26); tail.rectTransform.CC(Mathf.Clamp(cx - x, 24, w - 24), 0, 26, 26);
            var edge = ArcUI.Panel(bubble, tint, 0, 0, w, h, SidUI.RoundLg, "Edge");
            ArcUI.Panel(edge.transform, Color.white, 3, 3, w - 6, h - 6, SidUI.RoundLg, "Face");
            var label = ArcUI.Txt(bubble, text, 22, line.note ? SidUI.Heavy : SidUI.Bold, SidUI.Ink, TextAnchor.MiddleCenter, 18, 4, w - 36, h - 8);
            label.supportRichText = false; ArcUI.Fit(label, 15);
            ArcFx.Pop(bubble, 0.25f); ArcFx.Life(bubble, 5.5f, 0.4f);
        }

        // ------------------------------------------------------------------------------------------------ the open chat
        void OpenDrawer(bool focus)
        {
            if (SidMystery.Team == null) return;
            if (drawer) { if (focus && input) input.ActivateInputField(); return; }
            open = true;
            if (bubble) Destroy(bubble.gameObject);
            drawer = ArcUI.Box(stage, "Team chat", DX, DY, DW, DH);
            ArcUI.Shadow(drawer, 0, 0, DW, DH, 0.4f, 22);
            ArcUI.Panel(drawer, MysUI.Tan, -4, -4, DW + 8, DH + 8, SidUI.RoundLg, "Edge");
            ArcUI.Panel(drawer, MysUI.Cream, 0, 0, DW, DH, SidUI.RoundLg, "Card").raycastTarget = true;     // clicks stay in the chat
            // the head
            ArcUI.Panel(drawer, MysUI.Navy, 0, 0, DW, 62, SidUI.RoundLg, "Head");
            ArcUI.Panel(drawer, MysUI.Navy, 0, 32, DW, 30, null, "Head foot").sprite = null;
            Speech(drawer, 38, 33, Color.white);
            ArcUI.Txt(drawer, "Team chat", 28, ArcUI.Display, Color.white, TextAnchor.MiddleLeft, 66, 0, 220, 62);
            if (standalone && SidOnline.InSession)        // (from a club screen the town's chat would cover the puzzle)
                ArcUI.Btn(drawer, "Town chat", () => { Shut(); SidChat.Open(); }, ArcUI.Look.Glass, DW - 62 - 164, 11, 156, 44, 18);
            var x = SidUI.CloseButton(drawer, Shut, 44); ((RectTransform)x.transform).TL(DW - 54, 9, 44, 44);
            // the conversation
            var view = SidUI.Scroll(drawer, out list); view.TL(14, ListY, DW - 28, ListH);
            scroll = view.GetComponent<ScrollRect>();
            var v = list.gameObject.AddComponent<VerticalLayoutGroup>(); v.spacing = 6; v.padding = new RectOffset(0, 6, 4, 4);
            v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            SidUI.Fit(list);
            var lines = SidMystery.Chat;
            if (lines.Count == 0) Row(new SidMystery.ChatLine { text = "Say hello to your team!", note = true });
            foreach (var l in lines) Row(l);
            // six quick lines for the moment
            var t = SidMystery.Team;
            int[] quick = t.Phase == MysPhase.Lobby ? new[] { 5, 7, 6, 2, 3, 4 } : t.Phase >= MysPhase.Board ? new[] { 6, 7, 2, 3, 0, 4 } : new[] { 0, 1, 2, 6, 3, 4 };
            float cw = (DW - 28 - 8) / 2f;
            for (int i = 0; i < quick.Length; i++)
            {
                int k = quick[i];
                ArcUI.Btn(drawer, SidMystery.QuickLine(k), () => { SidMystery.SayQuick(k); if (input) input.ActivateInputField(); }, ArcUI.Look.Cream, 14 + (i % 2) * (cw + 8), QuickY + (i / 2) * 44, cw, 40, 18).name = "Quick " + k;
            }
            // the line to type in
            var field = ArcUI.Panel(drawer, Color.white, 14, FieldY, DW - 28 - 118, 56, SidUI.Pill, "Field"); field.raycastTarget = true;
            var fo = field.gameObject.AddComponent<Outline>(); fo.effectColor = MysUI.Tan; fo.effectDistance = new Vector2(2, -2);
            input = field.gameObject.AddComponent<InputField>();
            var it = SidUI.Label(field.transform, "", 21, SidUI.Bold, SidUI.Ink); it.rectTransform.Fill(18);
            var ph = SidUI.Label(field.transform, "Say something to your team…", 20, SidUI.Body, new Color(0.6f, 0.55f, 0.5f)); ph.rectTransform.Fill(18);
            it.supportRichText = false; it.horizontalOverflow = ph.horizontalOverflow = HorizontalWrapMode.Overflow;
            input.textComponent = it; input.placeholder = ph; input.characterLimit = SidMysteryHost.MaxSay; input.lineType = InputField.LineType.SingleLine;
            input.text = draft ?? "";
            // (onEndEdit also fires when the field merely loses focus: only Enter sends)
            input.onEndEdit.AddListener(_ => { if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Send(); });
            ArcUI.Btn(drawer, "Send", Send, ArcUI.Look.Sage, DW - 14 - 110, FieldY, 110, 56, 22);
            if (CanQuit) QuitLink(drawer, "Quit the case", DW / 2 - 100, QuitY, 200, 30, 16);
            ArcFx.Pop(drawer, 0.2f);
            Bottom();
            SidMystery.ReadAll();
            stripKey = null; Refresh();
            if (focus) input.ActivateInputField();
        }

        void Send()
        {
            if (!input) return;
            if (SidMystery.Say(input.text)) { input.text = ""; draft = ""; }
            input.ActivateInputField();
        }

        /// <summary>The close button: in town the whole window goes.</summary>
        void Shut() { if (standalone) { if (SidWindows.IsTop(window)) SidWindows.CloseTop(); } else CloseDrawer(); }

        void CloseDrawer()
        {
            open = false;
            if (input) draft = input.text;
            if (drawer) Destroy(drawer.gameObject);
            drawer = null; list = null; input = null; scroll = null;
            stripKey = null; Refresh();
        }

        void Bottom()
        {
            if (!scroll) return;
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 0;
        }

        /// <summary>One line of the conversation: the speaker's face, their name in their role's colour and what they
        /// said (never read as rich text); a note about the case is a line in the middle.</summary>
        void Row(SidMystery.ChatLine l)
        {
            if (!list) return;
            if (l.note)
            {
                var note = SidUI.Label(list, l.text, 17, SidUI.Bold, MysUI.NavySoft, TextAnchor.MiddleCenter, "Note");
                note.supportRichText = false;
                note.rectTransform.Size(0, Mathf.Max(30, SidUI.TextHeight(note, DW - 60) + 8));
                return;
            }
            var t = SidMystery.Team; var m = t?.Member(l.key);
            var tint = m != null ? Ring(m) : MysUI.NavySoft;
            var panel = SidUI.Panel(list, l.mine ? SidUI.Hex("#FFF1C9") : Color.white, SidUI.Round, "Line"); panel.raycastTarget = false;
            var h = panel.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(10, 12, 8, 8); h.spacing = 10; h.childAlignment = TextAnchor.UpperLeft;
            h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
            var face = SidUI.New("Face", panel.transform); face.Size(42, 42);
            if (m != null) MysUI.Avatar(face, m, tint, 21, 21, 42); else MysUI.Portrait(face, null, l.who, tint, 21, 21, 42);
            var col = SidUI.VStack(panel.transform, 0); col.Flex(1);
            var name = SidUI.Label(col, (l.mine ? "You" : l.who.Replace('\n', ' ')) + (m != null && m.roles != 0 ? "  ·  " + MysRoles.Names(m.roles) : ""), 16, SidUI.Heavy, Color.Lerp(tint, SidUI.Ink, 0.3f), TextAnchor.UpperLeft, "Name");
            name.supportRichText = false; name.horizontalOverflow = HorizontalWrapMode.Overflow;
            var text = SidUI.Label(col, l.text, 20, SidUI.Body, SidUI.Ink, TextAnchor.UpperLeft, "Text");
            text.supportRichText = false;
        }
    }
}
