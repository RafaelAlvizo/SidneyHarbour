using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The Voice chat window (Settings, the pause menu, the chat box): on/off, push-to-talk or open mic, mute,
    /// which microphone, its volume and open-mic sensitivity (with a live meter, so you can see where the gate opens),
    /// how loud other players are, how far voices carry when you host, and "hear myself" to check it all.
    /// While it is open the microphone runs (SidVoice.Testing), so the meter moves outside a session too.</summary>
    public static class SidVoiceSettings
    {
        static GameObject root;

        public static void Open()
        {
            if (root || !SidGame.I) return;
            var body = SidUI.Modal("Voice chat", out root, 1240, 900, "Talk to players near you in online sessions. Voices fade with distance.", SidWindows.CloseTop);
            root.name = "Voice settings";
            SidWindows.Push(root, () => { root = null; SidVoice.Testing = SidVoice.Loopback = false; SidSave.SaveSettings(); });
            SidVoice.Testing = true;
            var view = root.AddComponent<SidVoiceSettingsView>();
            view.Body = body;
            Build(view);
            SidAudio.Play("ui_open", 0.5f, true);
        }

        /// <summary>Redraw after a choice that changes what is shown (mode, microphone, devices plugged in or out).</summary>
        internal static void Redraw()
        {
            var view = root ? root.GetComponent<SidVoiceSettingsView>() : null;
            if (!view || !view.Body) return;
            SidUI.Clear(view.Body);
            Build(view);
        }

        static void Build(SidVoiceSettingsView view)
        {
            var s = SidSave.Settings;
            var cols = SidUI.HStack(view.Body, 46, 0, TextAnchor.UpperLeft, true); cols.Fill();
            var a = SidUI.VStack(cols, 12); a.Flex(1, 1); a.GetComponent<LayoutElement>().preferredWidth = 0;
            var b = SidUI.VStack(cols, 12); b.Flex(1, 1); b.GetComponent<LayoutElement>().preferredWidth = 0;

            // left: how you talk, and with which microphone
            Heading(a, "Talking");
            SidMenu.Toggle(a, "Voice chat in online sessions", s.voiceOn, v => { s.voiceOn = v; SidSave.SaveSettings(); });
            var mode = SidUI.HStack(a, 12); mode.Size(0, 64);
            var ptt = SidUI.Button(mode, "Push-to-talk · hold V", () => { s.openMic = false; SidSave.SaveSettings(); Redraw(); }, SidUI.Style.Secondary, 21, 0, 60);
            var open = SidUI.Button(mode, "Open mic", () => { s.openMic = true; SidSave.SaveSettings(); Redraw(); }, SidUI.Style.Secondary, 21, 0, 60);
            ((RectTransform)ptt.transform).Flex(1); ((RectTransform)open.transform).Flex(1);
            SidUI.SetChoice(ptt, !s.openMic); SidUI.SetChoice(open, s.openMic);
            Note(a, s.openMic ? "Open mic sends whenever your voice passes the line on the meter. Use headphones so friends don't hear themselves echo back."
                : "Hold V while you talk; nothing is sent while V is up.", 54);
            SidMenu.Toggle(a, "Mute my microphone (N)", s.micMuted, v => SidVoice.SetMuted(v));
            Heading(a, "Microphone");
            var devices = SidVoice.Devices;
            Device(a, "System default", "", s.micDevice);
            for (int i = 0; i < devices.Length && i < 4; i++) Device(a, devices[i], devices[i], s.micDevice);
            if (devices.Length == 0) Note(a, "No microphone is connected. You can still hear other players.", 50).color = SidUI.Coral;
            var problem = Note(a, SidVoice.Problem, 54); problem.color = SidUI.Coral; problem.name = "Mic problem";

            // right: levels
            Heading(b, "Levels");
            SidMenu.Slider(b, "Microphone volume", s.micGain / 2f, v => s.micGain = v * 2f);
            SidMenu.Slider(b, "Open mic sensitivity", s.micSensitivity, v => s.micSensitivity = v);
            var meterRow = SidUI.HStack(b, 14); meterRow.Size(0, 44);
            SidUI.Label(meterRow, "Your mic", 22, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleLeft, "Meter caption").rectTransform.Size(150, 40);
            var track = SidUI.Panel(meterRow, new Color(0, 0, 0, 0.1f), SidUI.Pill, "Mic meter"); ((RectTransform)track.transform).Size(0, 22).Flex(1);
            var fill = SidUI.Panel(track.transform, SidUI.Sea, SidUI.Pill, "Fill");
            ((RectTransform)fill.transform).Place(Vector2.zero, new Vector2(0, 1), Vector2.zero, Vector2.zero);
            var mark = SidUI.Panel(track.transform, SidUI.Ink, null, "Threshold"); mark.sprite = null;
            ((RectTransform)mark.transform).Place(new Vector2(0, -0.3f), new Vector2(0, 1.3f), new Vector2(-2, 0), new Vector2(2, 0));
            var gate = SidUI.Label(b, "", 20, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleLeft, "Gate state"); gate.rectTransform.Size(0, 34);
            SidMenu.Slider(b, "Other players' voices", s.voice, v => s.voice = v);
            Text rangeCaption = null;
            SidMenu.Slider(b, RangeText(s.voiceRange), Mathf.InverseLerp(SidVoice.MinRange, SidVoice.MaxRange, s.voiceRange), v =>
            {
                s.voiceRange = Mathf.Round(Mathf.Lerp(SidVoice.MinRange, SidVoice.MaxRange, v));
                if (rangeCaption) rangeCaption.text = RangeText(s.voiceRange);
            });
            rangeCaption = b.GetChild(b.childCount - 1).GetComponentInChildren<Text>();
            Note(b, SidOnline.InSession && !SidOnline.IsHost ? "This session uses the host's range: " + Mathf.RoundToInt(SidNetPlayer.VoiceRange) + " m."
                : "In towns you host, players further apart than this can't hear each other.", 50);
            SidMenu.Toggle(b, "Hear myself (mic test)", SidVoice.Loopback, v => SidVoice.Loopback = v);
            view.Hook(fill, mark, gate, problem, devices.Length);
        }

        static void Heading(Transform t, string text) => SidUI.Label(t, text, 20, SidUI.Heavy, SidUI.Sage).rectTransform.Size(0, 30);
        static Text Note(Transform t, string text, float h) { var l = SidUI.Label(t, text, 19, SidUI.Body, SidUI.InkSoft, TextAnchor.UpperLeft); l.rectTransform.Size(0, h); return l; }
        static string RangeText(float m) => "Voice range (hosting): " + Mathf.RoundToInt(m) + " m";

        static void Device(Transform parent, string label, string id, string current)
        {
            var b = SidUI.Button(parent, label, () => { SidVoice.UseDevice(id); Redraw(); }, SidUI.Style.Secondary, 20, 0, 52);
            SidUI.SetChoice(b, (current ?? "") == id);
        }
    }
}
