using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The voice line at the bottom left during an online session: your microphone (hold V / talking / open mic
    /// with its level / muted / no microphone) and who you can hear talking right now.  Above it, the chat feed
    /// (SidChatView).  Made on the HUD canvas when a session starts; hides itself outside sessions and in menus.</summary>
    public class SidVoiceHud : MonoBehaviour
    {
        static SidVoiceHud I;
        RectTransform pill; Image dot, meterFill; Text label, talkers; GameObject meter;
        string lastText, lastTalkers; Color lastColor;
        readonly StringBuilder sb = new StringBuilder();
        readonly List<string> names = new List<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => I = null;

        public static void Ensure()
        {
            if (I || !SidUI.RootRT) return;
            var root = SidUI.New("Voice HUD", SidUI.RootRT);
            root.At(Vector2.zero, new Vector2(344, 108), new Vector2(1000, 44));      // right of the minimap (bottom-left, SH-051)
            I = root.gameObject.AddComponent<SidVoiceHud>();
            I.Build(root);
        }

        void Build(RectTransform root)
        {
            var bg = SidUI.Panel(root, new Color(0.17f, 0.14f, 0.13f, 0.72f), SidUI.Pill, "Voice pill");
            bg.raycastTarget = false;
            pill = (RectTransform)bg.transform;
            pill.anchorMin = pill.anchorMax = pill.pivot = new Vector2(0, 0.5f); pill.anchoredPosition = Vector2.zero; pill.sizeDelta = new Vector2(260, 42);
            dot = SidUI.Icon(pill, SidUI.Circle, SidUI.InkSoft, 16);
            ((RectTransform)dot.transform).At(new Vector2(0, 0.5f), new Vector2(16, 0), new Vector2(16, 16));
            label = SidUI.Label(pill, "", 19, SidUI.Bold, Color.white, TextAnchor.MiddleLeft, "Voice state");
            label.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(42, 0), new Vector2(-14, 0));
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            var track = SidUI.Panel(pill, new Color(1, 1, 1, 0.18f), SidUI.Pill, "Mic meter"); track.raycastTarget = false;
            meter = track.gameObject;
            ((RectTransform)track.transform).At(new Vector2(1, 0.5f), new Vector2(-14, 0), new Vector2(70, 8));
            meterFill = SidUI.Panel(track.transform, SidUI.Sage, SidUI.Pill, "Fill"); meterFill.raycastTarget = false;
            ((RectTransform)meterFill.transform).Place(Vector2.zero, new Vector2(0, 1), Vector2.zero, Vector2.zero);
            talkers = SidUI.Label(root, "", 19, SidUI.Bold, Color.white, TextAnchor.MiddleLeft, "Voice talkers");
            talkers.rectTransform.Place(Vector2.zero, Vector2.one, new Vector2(276, 0), Vector2.zero);
            talkers.horizontalOverflow = HorizontalWrapMode.Overflow;
            var sh = talkers.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.6f); sh.effectDistance = new Vector2(1.5f, -1.5f);
        }

        void LateUpdate()
        {
            var g = SidGame.I; var s = SidSave.Settings;
            bool show = SidVoice.SessionActive && g && g.Started && (g.Mode == SidGame.GameMode.Play || g.Mode == SidGame.GameMode.Phone || g.Mode == SidGame.GameMode.Window);
            if (pill.gameObject.activeSelf != show) { pill.gameObject.SetActive(show); talkers.gameObject.SetActive(show); }
            if (!show) return;
            string text; Color c; bool level = false;
            if (!s.voiceOn) { text = "Voice chat off"; c = SidUI.InkSoft; }
            else if (SidVoice.State == SidVoice.Mic.NoDevice) { text = "No microphone · listening only"; c = SidUI.Coral; }
            else if (SidVoice.State == SidVoice.Mic.Blocked || SidVoice.State == SidVoice.Mic.Failed) { text = "Microphone unavailable"; c = SidUI.Coral; }
            else if (s.micMuted) { text = "Mic muted · N to unmute"; c = SidUI.Coral; }
            else if (SidVoice.Transmitting) { text = "Talking"; c = SidUI.Sage; level = s.openMic; }
            else if (s.openMic) { text = "Open mic"; c = SidUI.Sky; level = true; }
            else { text = "Hold V to talk"; c = SidUI.Hex("#D9CFC4"); }
            if (text != lastText || c != lastColor)
            {
                lastText = text; lastColor = c;
                label.text = text; dot.color = c;
                pill.sizeDelta = new Vector2(Mathf.Max(170, label.preferredWidth + 60 + (level ? 84 : 0)), 42);
            }
            if (meter.activeSelf != level) { meter.SetActive(level); lastText = null; }
            if (level) SidUI.SetBar(meterFill, Mathf.InverseLerp(-70, -10, SidVoice.Level));
            float pulse = SidVoice.Transmitting ? 1f + 0.25f * Mathf.Sin(Time.unscaledTime * 12f) : 1f;
            dot.transform.localScale = Vector3.one * pulse;
            // who is talking that you can hear
            names.Clear();
            foreach (var p in SidNetPlayer.All)
                if (p && !p.IsOwner && SidVoice.IsTalking(p) && !SidSocial.IsBlocked(p.SocialId))
                    names.Add(SidSocial.MutesVoice(p.SocialId) ? p.PlayerName + " (muted)" : p.PlayerName);
            sb.Clear();
            if (names.Count > 0) sb.Append(string.Join(", ", names)).Append(names.Count == 1 ? " is talking" : " are talking");
            var t = sb.ToString();
            if (t != lastTalkers) { lastTalkers = t; talkers.text = t; }
        }
    }
}
