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
            if (root || !SidGame.I || SidOnline.PersonalTown) return;
            var body = SidSettingsUI.Window("Voice chat", "mic", out root, new Vector2(1760, 850), SidWindows.CloseTop, "Talk to players near you in online sessions. Voices fade with distance.");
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
            var cols = SidUI.HStack(view.Body, 48, 0, TextAnchor.UpperLeft, true); cols.Fill();
            var a = SidUI.VStack(cols, 8); a.Flex(.94f, 1);
            var b = SidUI.VStack(cols, 8); b.Flex(1.06f, 1);
            foreach (var column in new[] { a, b })
            {
                var layout = column.GetComponent<LayoutElement>(); layout.minWidth = layout.preferredWidth = 0;
            }
            var divider = SidUI.Panel(view.Body, SidUI.Hex("#E9E0D5"), null, "Column divider"); divider.sprite = null; divider.raycastTarget = false;
            ((RectTransform)divider.transform).Place(new Vector2(.47f, 0), new Vector2(.47f, 1), new Vector2(0, 8), new Vector2(2, -8));

            // left: how you talk, and with which microphone
            Heading(a, "Talking");
            SidSettingsUI.Toggle(a, "Voice chat in online sessions", s.voiceOn, v => { s.voiceOn = v; SidSave.SaveSettings(); }, false, 52);
            var mode = SidUI.HStack(a, 12); mode.Size(0, 64);
            var ptt = SidUI.Button(mode, "Push-to-talk · hold V", () => { s.openMic = false; SidSave.SaveSettings(); Redraw(); }, SidUI.Style.Secondary, 21, 0, 60);
            var open = SidUI.Button(mode, "Open mic", () => { s.openMic = true; SidSave.SaveSettings(); Redraw(); }, SidUI.Style.Secondary, 21, 0, 60);
            ((RectTransform)ptt.transform).Flex(1); ((RectTransform)open.transform).Flex(1);
            SidSettingsUI.Paint(ptt, !s.openMic); SidSettingsUI.Paint(open, s.openMic);
            Note(a, s.openMic ? "Open mic sends whenever your voice passes the line on the meter. Use headphones so friends don't hear themselves echo back."
                : "Hold V while you talk; nothing is sent while V is up.", 54);
            SidSettingsUI.Toggle(a, "Mute my microphone (N)", s.micMuted, v => SidVoice.SetMuted(v), false, 52);
            Heading(a, "Microphone");
            var devices = SidVoice.Devices;
            // Keep every available device accessible without growing beyond the window.
            var deviceScroll = SidUI.Scroll(a, out var deviceContent); deviceScroll.Size(0, 138).Flex(0, 1);
            var deviceLayout = deviceContent.gameObject.AddComponent<VerticalLayoutGroup>();
            deviceLayout.spacing = 8; deviceLayout.childControlWidth = deviceLayout.childControlHeight = true;
            deviceLayout.childForceExpandWidth = true; deviceLayout.childForceExpandHeight = false;
            SidUI.Fit(deviceContent);
            Device(deviceContent, "System default", "", s.micDevice);
            for (int i = 0; i < devices.Length && i < 4; i++) Device(deviceContent, devices[i], devices[i], s.micDevice);
            if (devices.Length == 0) Note(deviceContent, "No microphone is connected. You can still hear other players.", 50).color = SidUI.Coral;
            var problem = Note(a, SidVoice.Problem, 30); problem.color = SidUI.Coral; problem.name = "Mic problem";
            // right: levels
            Heading(b, "Levels");
            SidSettingsUI.Slider(b, "Microphone volume", s.micGain / 2f, v => s.micGain = v * 2f, 300, null, 56);
            SidSettingsUI.Slider(b, "Open mic sensitivity", s.micSensitivity, v => s.micSensitivity = v, 300, null, 56);
            var meterRow = SidUI.HStack(b, 14); meterRow.Size(0, 44);
            SidUI.Label(meterRow, "Your mic", 22, SidUI.Bold, SidUI.Ink, TextAnchor.MiddleLeft, "Meter caption").rectTransform.Size(300, 40);
            var track = SidUI.Panel(meterRow, new Color(0, 0, 0, 0.1f), SidUI.Pill, "Mic meter"); ((RectTransform)track.transform).Size(0, 22).Flex(1);
            var fill = SidUI.Panel(track.transform, SidUI.Sea, SidUI.Pill, "Fill");
            ((RectTransform)fill.transform).Place(Vector2.zero, new Vector2(0, 1), Vector2.zero, Vector2.zero);
            var mark = SidUI.Panel(track.transform, SidUI.Ink, null, "Threshold"); mark.sprite = null;
            ((RectTransform)mark.transform).Place(new Vector2(0, -0.3f), new Vector2(0, 1.3f), new Vector2(-2, 0), new Vector2(2, 0));
            var gate = SidUI.Label(b, "", 20, SidUI.Bold, SidUI.InkSoft, TextAnchor.MiddleLeft, "Gate state"); gate.rectTransform.Size(0, 34);
            SidSettingsUI.Slider(b, "Other players' voices", s.voice, v => { s.voice = v; SidVoiceSpeaker.ApplySettings(); }, 300, null, 56);
            Text rangeCaption = null;
            SidSettingsUI.Slider(b, RangeText(s.voiceRange), Mathf.InverseLerp(SidVoice.MinRange, SidVoice.MaxRange, s.voiceRange), v =>
            {
                s.voiceRange = Mathf.Round(Mathf.Lerp(SidVoice.MinRange, SidVoice.MaxRange, v));
                if (rangeCaption) rangeCaption.text = RangeText(s.voiceRange);
            }, 300, null, 64);
            rangeCaption = b.GetChild(b.childCount - 1).GetComponentInChildren<Text>();
            Note(b, SidOnline.InSession && !SidOnline.IsHost ? "This session uses the host's range: " + Mathf.RoundToInt(SidNetPlayer.VoiceRange) + " m."
                : "In towns you host, players further apart than this can't hear each other.", 50);
            SidSettingsUI.Toggle(b, "Hear myself (mic test)", SidVoice.Loopback, v => SidVoice.Loopback = v, false, 52);
            view.Hook(fill, mark, gate, problem, devices.Length);
        }

        static void Heading(Transform t, string text) => SidSettingsUI.Heading(t, text, null, 44);
        static Text Note(Transform t, string text, float h) { var l = SidSettingsUI.Text(t, text, 22, SidUI.InkSoft); l.rectTransform.Size(0, h); return l; }
        static string RangeText(float m) => "Voice range (hosting): " + Mathf.RoundToInt(m) + " m";

        static void Device(Transform parent, string label, string id, string current)
        {
            var b = SidSettingsUI.Button(parent, label, () => { SidVoice.UseDevice(id); Redraw(); }, 60);
            SidSettingsUI.Paint(b, (current ?? "") == id);
        }
    }
}
