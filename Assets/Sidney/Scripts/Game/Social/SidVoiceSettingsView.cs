using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Keeps the Voice chat window live: the microphone meter and the open-mic line, whether the gate is open,
    /// the microphone's problem line, and a redraw when a microphone is plugged in or out.</summary>
    public class SidVoiceSettingsView : MonoBehaviour
    {
        public RectTransform Body;
        Image fill, mark; Text gate, problem; int deviceCount;

        public void Hook(Image fill, Image mark, Text gate, Text problem, int devices)
        {
            this.fill = fill; this.mark = mark; this.gate = gate; this.problem = problem; deviceCount = devices;
        }

        static float Meter(float db) => Mathf.InverseLerp(-70, -10, db);

        void Update()
        {
            if (!fill) return;
            if (SidVoice.Devices.Length != deviceCount) { SidVoiceSettings.Redraw(); return; }
            var s = SidSave.Settings;
            SidUI.SetBar(fill, Meter(SidVoice.Level));
            fill.color = SidVoice.GateOpen ? SidUI.Sage : SidUI.Sea;
            var r = (RectTransform)mark.transform; float x = Meter(SidVoice.Threshold);
            r.anchorMin = new Vector2(x, -0.3f); r.anchorMax = new Vector2(x, 1.3f);
            mark.gameObject.SetActive(s.openMic);
            gate.text = s.micMuted ? "Muted: nothing is sent" : !s.voiceOn ? "Voice chat is off"
                : SidVoice.GateOpen ? (SidOnline.InSession ? "Sending your voice" : "Your voice would be sent now")
                : s.openMic ? "Quiet: speak up past the line" : "Hold V to talk";
            gate.color = SidVoice.GateOpen ? SidUI.SageDark : SidUI.InkSoft;
            problem.text = SidVoice.Problem;
        }
    }
}
