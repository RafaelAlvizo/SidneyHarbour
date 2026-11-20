using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The tutorial's practice chat (T in the meadow, SidNet.OpenChat): the same box, in the same place, as the
    /// real chat in an online town (SidChatView), with a couple of friendly example lines.  What you type stays on this
    /// computer; the neighbour from the green answers.  Esc closes it, as in town.</summary>
    public static class SidTutorialChat
    {
        static GameObject box; static RectTransform list; static InputField input; static ScrollRect scroll; static Text hint;
        static MonoBehaviour host;
        public static bool IsOpen => box;
        /// <summary>Lines the player sent this time the box was open.</summary>
        public static int Sent { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { box = null; list = null; input = null; scroll = null; hint = null; host = null; Sent = 0; }

        public static void Open(MonoBehaviour coroutines, string neighbour)
        {
            if (box || !SidUI.RootRT) return;
            host = coroutines; Sent = 0;
            var dim = SidUI.New("Practice chat", SidUI.RootRT); dim.Fill();
            box = dim.gameObject;
            var catcher = box.AddComponent<Image>(); catcher.color = new Color(0, 0, 0, 0.12f);
            var card = SidUI.Panel(dim, SidUI.Paper, SidUI.RoundLg, "Card", true);
            var cr = ((RectTransform)card.transform).At(Vector2.zero, new Vector2(34, 124), new Vector2(820, 540));
            var title = SidUI.Label(cr, "Chat", 32, SidUI.Title, SidUI.Ink, TextAnchor.MiddleLeft, "Title");
            title.rectTransform.Place(new Vector2(0, 1), Vector2.one, new Vector2(26, -64), new Vector2(-300, -10));
            var practice = SidUI.Panel(cr, SidUI.Hex("#FFE3A3"), SidUI.Pill, "Practice");
            ((RectTransform)practice.transform).At(new Vector2(1, 1), new Vector2(-84, -16), new Vector2(200, 40));
            var pt = SidUI.Label(practice.transform, "Practice", 19, SidUI.Heavy, SidUI.Hex("#8A5A1C"), TextAnchor.MiddleCenter); pt.rectTransform.Fill(4);
            var x = SidUI.CloseButton(cr, SidWindows.CloseTop, 46); ((RectTransform)x.transform).At(new Vector2(1, 1), new Vector2(-16, -12), new Vector2(46, 46));
            var view = SidUI.Scroll(cr, out list); view.Place(Vector2.zero, Vector2.one, new Vector2(18, 128), new Vector2(-18, -72));
            scroll = view.GetComponent<ScrollRect>();
            var v = list.gameObject.AddComponent<VerticalLayoutGroup>(); v.spacing = 6; v.childControlWidth = v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            v.padding = new RectOffset(0, 8, 4, 4);
            SidUI.Fit(list);
            Note("This is a practice chat. In an online town, everyone in town can read what you write here.");
            Line(neighbour, "Good morning, everyone! The sun is out today.", false);
            Line("Finn", "Anyone fancy fishing off the pier later?", false);
            // the line to type in, and Send
            var field = SidUI.Panel(cr, Color.white, SidUI.Pill, "Field Chat");
            ((RectTransform)field.transform).Place(Vector2.zero, new Vector2(1, 0), new Vector2(18, 58), new Vector2(-150, 116));
            input = field.gameObject.AddComponent<InputField>();
            var it = SidUI.Label(field.transform, "", 23, SidUI.Bold, SidUI.Ink); it.rectTransform.Fill(18);
            var ph = SidUI.Label(field.transform, "Type a friendly hello here...", 22, SidUI.Body, new Color(0.6f, 0.55f, 0.5f)); ph.rectTransform.Fill(18);
            it.supportRichText = false; it.horizontalOverflow = ph.horizontalOverflow = HorizontalWrapMode.Overflow;
            input.textComponent = it; input.placeholder = ph; input.characterLimit = SidChat.MaxLength; input.lineType = InputField.LineType.SingleLine;
            input.onEndEdit.AddListener(Submitted);
            var send = SidUI.Button(cr, "Send", () => Submit(input.text), SidUI.Style.Primary, 22, 116, 58);
            ((RectTransform)send.transform).At(new Vector2(1, 0), new Vector2(-18, 58), new Vector2(116, 58));
            hint = SidUI.Label(cr, "Type a message, then press Enter to send it.  Esc closes the chat.", 20, SidUI.Bold, SidUI.SageDark, TextAnchor.MiddleLeft, "Hint");
            hint.rectTransform.Place(Vector2.zero, new Vector2(1, 0), new Vector2(26, 12), new Vector2(-18, 52));
            SidWindows.Push(box, Cleanup);
            input.ActivateInputField();
            SidAudio.Play("ui_open", 0.4f, true);
        }

        public static void Close() { if (box && SidWindows.IsTracked(box)) SidWindows.CloseTop(); }

        /// <summary>Automated checks: send a line as Enter would.</summary>
        internal static void TestSend(string text) => Submit(text);

        static void Cleanup()
        {
            box = null; list = null; input = null; scroll = null; hint = null;
        }

        static void Submitted(string text)
        {
            // onEndEdit also fires when the field merely loses focus: only Enter sends
            if (!Input.GetKeyDown(KeyCode.Return) && !Input.GetKeyDown(KeyCode.KeypadEnter)) return;
            Submit(text);
        }

        static void Submit(string text)
        {
            if (!box) return;
            text = SidChat.Clean(text ?? "");
            if (string.IsNullOrWhiteSpace(text))
            {
                if (hint) { hint.text = "Type a few words first (for example: Hello!), then press Enter."; hint.color = SidUI.Coral; }
                input.ActivateInputField();
                return;
            }
            string me = string.IsNullOrEmpty(SidSave.Settings.playerName) ? "You" : SidSave.Settings.playerName;
            Line(me, text, true);
            input.text = ""; input.ActivateInputField();
            SidAudio.Play("chat", 0.45f, true);
            Sent++;
            if (hint) { hint.text = "Sent! Everyone in an online town would see it. Press Esc to close the chat."; hint.color = SidUI.SageDark; }
            if (host && Sent == 1) host.StartCoroutine(Reply(me));
        }

        static IEnumerator Reply(string me)
        {
            yield return new WaitForSecondsRealtime(1.1f);
            if (!box) yield break;
            Line(SidTutorial.NeighbourName, "Hello, " + me + "! Lovely to see you here.", false);
            SidAudio.Play("chat", 0.35f, true);
        }

        static void Note(string text)
        {
            var row = SidUI.Panel(list, SidUI.Cream, SidUI.Round, "Chat note"); row.raycastTarget = false;
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>(); h.padding = new RectOffset(14, 14, 8, 8);
            h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = true; h.childForceExpandHeight = false;
            var t = SidUI.Label(row.transform, text, 20, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft, "Chat note");
            t.supportRichText = false; t.fontStyle = FontStyle.Italic;
            Scroll();
        }

        static void Line(string name, string text, bool mine)
        {
            if (!list) return;
            var panel = SidUI.Panel(list, mine ? SidUI.Hex("#FFF1C9") : SidUI.Cream, SidUI.Round, "Chat line"); panel.raycastTarget = false;
            var h = panel.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.padding = new RectOffset(14, 14, 8, 8); h.spacing = 8; h.childAlignment = TextAnchor.UpperLeft;
            h.childControlWidth = h.childControlHeight = true; h.childForceExpandWidth = h.childForceExpandHeight = false;
            var n = SidUI.Label(panel.transform, name + ":", 22, SidUI.Heavy, mine ? SidUI.Hex("#B07A1C") : SidUI.SageDark, TextAnchor.UpperLeft, "Chat name");
            n.supportRichText = false; n.horizontalOverflow = HorizontalWrapMode.Overflow;
            var t = SidUI.Label(panel.transform, text, 22, SidUI.Body, SidUI.Ink, TextAnchor.UpperLeft, "Chat text");
            t.supportRichText = false; t.rectTransform.Flex(1);
            t.GetComponent<LayoutElement>().minWidth = 120;
            Scroll();
        }

        static void Scroll()
        {
            Canvas.ForceUpdateCanvases();
            if (scroll) scroll.verticalNormalizedPosition = 0;
        }
    }
}
