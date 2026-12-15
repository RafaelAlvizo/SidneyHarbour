using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Proximity voice chat for online sessions.  The microphone is read in 20 ms frames at 16 kHz; push-to-talk
    /// (hold V) or open mic (a voice gate with adjustable sensitivity) decides what is sent; pairs of frames go to the host
    /// as one packet (SidVoiceCodec), and the host passes each packet on only to players within the voice range
    /// (SidNetPlayerSocial), so nobody further away receives it.  Each remote voice plays from that player's avatar
    /// (SidVoiceSpeaker): placed in 3D, fading with distance, silent beyond the range.  The microphone only runs during a
    /// session with voice chat on (or while the settings window tests it).  No microphone, one unplugged mid-game, one
    /// Windows won't let the game use: each is noticed, told to the player, and voice carries on listen-only.</summary>
    public class SidVoice : MonoBehaviour
    {
        public static SidVoice I;
        internal static bool SessionActive => SidOnline.InSession && !SidOnline.PersonalTown;
        public const float MinRange = 8, MaxRange = 48;
        /// <summary>Within this distance a voice plays at its full volume.</summary>
        public const float NearDistance = 2.5f;
        const int Frame = SidVoiceCodec.Frame, PacketSamples = Frame * SidVoiceCodec.FramesPerPacket;
        const float Hangover = 0.45f;              // the open-mic gate stays open this long after the voice drops
        public enum Mic { Off, Starting, Live, NoDevice, Blocked, Failed }

        public static Mic State { get; private set; } = Mic.Off;
        /// <summary>Microphones Windows offers (refreshed every two seconds while voice is in use).</summary>
        public static string[] Devices { get; private set; } = new string[0];
        /// <summary>The microphone being recorded ("" = the system default).</summary>
        public static string Device { get; private set; } = "";
        public static bool HasMicrophone => (TestTone || Devices.Length > 0) && State != Mic.Failed && State != Mic.Blocked && State != Mic.NoDevice;
        /// <summary>Your voice is going out to the session right now.</summary>
        public static bool Transmitting { get; private set; }
        /// <summary>The gate is open (push-to-talk held, or open mic hearing you), session or not.</summary>
        public static bool GateOpen { get; private set; }
        /// <summary>Loudness of the last frame after the mic gain (dBFS, -90 = silence).</summary>
        public static float Level { get; private set; } = -90;
        /// <summary>The open-mic gate opens above this (dBFS): sensitivity 0 needs -28 dB, 1 opens at -62 dB.</summary>
        public static float Threshold => -28f - 34f * Mathf.Clamp01(SidSave.Settings.micSensitivity);
        /// <summary>The voice range of this session (the host's choice), or your own setting when you're on your own.</summary>
        public static float Range { get; private set; } = 24;
        /// <summary>The settings window keeps the mic open for its meter, and can play you back to yourself.</summary>
        public static bool Testing, Loopback;
        /// <summary>A short explanation of the microphone's state for the HUD and settings ("" when it's fine).</summary>
        public static string Problem => State == Mic.NoDevice ? "No microphone found. You can still hear others."
            : State == Mic.Blocked ? "Your microphone is silent. If Windows blocks it: Settings › Privacy & security › Microphone › let desktop apps use it."
            : State == Mic.Failed ? "The microphone couldn't start (another app may be using it). Trying again..." : "";

        // automated tests (SidSocialTest): a generated voice instead of the microphone, and a held push-to-talk
        internal static bool TestTone, TestHoldTalk;
        internal static int Sent, Received, RoutedPackets, RoutedListeners;
        /// <summary>Host, per speaker: packets passed on and listeners they reached (the tests read these).</summary>
        internal static readonly System.Collections.Generic.Dictionary<ulong, Vector2Int> RoutedBy = new System.Collections.Generic.Dictionary<ulong, Vector2Int>();

        AudioClip clip; string recDevice; int recRate, readPos, frameLen;
        float[] raw = new float[0];
        readonly float[] frame = new float[Frame], preroll = new float[Frame], packet = new float[PacketSamples];
        int packetFill; bool hasPreroll; ushort seq;
        SidVoiceCodec.State enc;
        float gateUntil, silentFor, deviceTimer, restartAt, toneClock, testAcc;
        bool pttHeld, askedPermission, warnedDevice;
        SidVoiceSpeaker loop;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            I = null; State = Mic.Off; Devices = new string[0]; Device = ""; Transmitting = GateOpen = false; Level = -90; Range = 24;
            Testing = Loopback = TestTone = TestHoldTalk = false; Sent = Received = RoutedPackets = RoutedListeners = 0; RoutedBy.Clear();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I) return;
            I = new GameObject("Sidney Voice").AddComponent<SidVoice>();
            DontDestroyOnLoad(I.gameObject);
            TestTone = Array.Exists(Environment.GetCommandLineArgs(), a => string.Equals(a, "-sidneyVoiceTone", StringComparison.OrdinalIgnoreCase));
        }

        void OnDestroy() { if (I == this) I = null; StopMic(Mic.Off); }

        // ------------------------------------------------------------ choices (settings window, keys)
        public static void SetMuted(bool muted)
        {
            var s = SidSave.Settings;
            if (s.micMuted == muted) return;
            s.micMuted = muted; SidSave.SaveSettings();
            SidHUD.I?.Toast(muted ? "Microphone muted (N to unmute)" : "Microphone on", muted ? SidUI.Coral : SidUI.Sea, 2);
        }

        /// <summary>Record from this microphone ("" = the system default) from now on.</summary>
        public static void UseDevice(string name)
        {
            SidSave.Settings.micDevice = name ?? ""; SidSave.SaveSettings();
            if (I) { I.warnedDevice = false; I.StopMic(Mic.Off); I.restartAt = 0; }
        }

        /// <summary>A voice's loudness at distance <paramref name="d"/>: full within <see cref="NearDistance"/>, then
        /// falling roughly as it does in the open, and fading smoothly to nothing at <paramref name="range"/>.</summary>
        public static float Falloff(float d, float range)
        {
            if (d >= range) return 0;
            if (d <= NearDistance) return 1;
            float inverse = NearDistance / (NearDistance + 0.6f * (d - NearDistance));
            float edge = Mathf.InverseLerp(range, range * 0.7f, d);
            return inverse * edge * edge * (3 - 2 * edge);
        }

        /// <summary>Is this player talking right now (as heard here, or you yourself)?</summary>
        public static bool IsTalking(SidNetPlayer p) => p && (p.IsOwner ? Transmitting : p.Speaker && p.Speaker.Talking);

        // ------------------------------------------------------------ network (SidNetPlayerSocial)
        internal static void Receive(SidNetPlayer from, ushort seq, byte[] data)
        {
            if (!SessionActive) return;
            Received++;
            if (!from || from.IsOwner || SidSocial.IsBlocked(from.SocialId)) return;
            if (!from.Speaker) from.Speaker = SidVoiceSpeaker.Attach(from);
            from.Speaker.Push(seq, data);
        }
        /// <summary>Host: a packet was passed on to <paramref name="listeners"/> players (the tests count these).</summary>
        internal static void Routed(SidNetPlayer from, int listeners)
        {
            RoutedPackets++; RoutedListeners += listeners;
            RoutedBy.TryGetValue(from.OwnerClientId, out var v);
            RoutedBy[from.OwnerClientId] = new Vector2Int(v.x + 1, v.y + listeners);
        }

        // ------------------------------------------------------------ frame
        void Update()
        {
            var s = SidSave.Settings;
            bool session = SessionActive && SidNetPlayer.Local;
            Range = session ? SidNetPlayer.VoiceRange : Mathf.Clamp(s.voiceRange, MinRange, MaxRange);
            bool want = (s.voiceOn && session) || (Testing && !SidOnline.PersonalTown);
            if (want && (deviceTimer -= Time.unscaledDeltaTime) <= 0) { deviceTimer = 2; RefreshDevices(); }     // only while voice is in use
            if (want && !clip && !TestTone && Time.unscaledTime >= restartAt) StartMic();
            else if (!want && (clip || State != Mic.Off)) StopMic(Mic.Off);
            if (session) SidVoiceHud.Ensure();
            Keys(session);
            if (want) Capture(session);
            else { Transmitting = GateOpen = false; Level = -90; }
            if (loop && !(Testing && Loopback)) { Destroy(loop.gameObject); loop = null; }
        }

        void Keys(bool session)
        {
            var g = SidGame.I;
            bool keys = g && (g.Started || Testing) && !Typing();
            // V works while playing, on the phone, and in the voice settings window (to try it out)
            pttHeld = TestHoldTalk || keys && (g.Mode == SidGame.GameMode.Play || g.Mode == SidGame.GameMode.Phone || Testing) && Input.GetKey(KeyCode.V);
            if (session && keys && g.CanUseGameplayInput && Input.GetKeyDown(KeyCode.N)) SetMuted(!SidSave.Settings.micMuted);
        }

        static bool Typing()
        {
            var es = EventSystem.current; var go = es ? es.currentSelectedGameObject : null;
            var field = go ? go.GetComponent<InputField>() : null;
            return field && field.isFocused || SidPhone.Typing;      // (the phone's Add Friends search is UI Toolkit)
        }

        void RefreshDevices()
        {
            string[] now;
            try { now = Microphone.devices ?? new string[0]; } catch { now = new string[0]; }
            bool changed = now.Length != Devices.Length;
            for (int i = 0; !changed && i < now.Length; i++) changed = now[i] != Devices[i];
            Devices = now;
            if (!changed) return;
            SidOnline.Log("voice: microphones " + (now.Length == 0 ? "(none)" : string.Join(", ", now)));
            // the microphone we record from went away, or one turned up after there was none
            if (clip && !string.IsNullOrEmpty(recDevice) && Array.IndexOf(now, recDevice) < 0) { StopMic(Mic.Off); restartAt = 0; }
            if (State == Mic.NoDevice && now.Length > 0) restartAt = 0;
        }

        void StartMic()
        {
            var s = SidSave.Settings;
            RefreshDevices();
            if (Devices.Length == 0) { State = Mic.NoDevice; restartAt = Time.unscaledTime + 3; return; }
            if (!Application.HasUserAuthorization(UserAuthorization.Microphone))
            {
                if (!askedPermission) { askedPermission = true; Application.RequestUserAuthorization(UserAuthorization.Microphone); }
                State = Mic.Blocked; restartAt = Time.unscaledTime + 2; return;
            }
            string want = s.micDevice ?? "";
            if (want.Length > 0 && Array.IndexOf(Devices, want) < 0)
            {
                if (!warnedDevice) { warnedDevice = true; SidHUD.I?.Toast("Your chosen microphone isn't connected, so voice chat uses the default one.", SidUI.Coral, 5); }
                want = "";
            }
            string api = want.Length > 0 ? want : null;
            int rate = SidVoiceCodec.Rate;
            try
            {
                Microphone.GetDeviceCaps(api, out int min, out int max);
                if (min > 0 || max > 0) rate = Mathf.Clamp(rate, Mathf.Max(1, min), max > 0 ? max : int.MaxValue);
                clip = Microphone.Start(api, true, 1, rate);
            }
            catch (Exception e) { Debug.LogWarning("voice: " + e.Message); clip = null; }
            if (!clip) { State = Mic.Failed; restartAt = Time.unscaledTime + 5; return; }
            recDevice = api; Device = want; recRate = clip.frequency;
            frameLen = Mathf.Max(1, recRate / 50);
            if (raw.Length != frameLen) raw = new float[frameLen];
            readPos = 0; silentFor = 0; hasPreroll = false; packetFill = 0;
            State = Mic.Starting;
            SidOnline.Log("voice: microphone " + (api ?? "(default)") + " at " + recRate + " Hz");
        }

        void StopMic(Mic now)
        {
            if (clip)
            {
                try { Microphone.End(recDevice); } catch { }
                Destroy(clip);
            }
            clip = null;
            if (Transmitting) Flush(true);
            Transmitting = GateOpen = false; packetFill = 0; hasPreroll = false;
            State = now;
        }

        void Capture(bool session)
        {
            if (TestTone)
            {
                State = Mic.Live;
                testAcc += Time.unscaledDeltaTime * SidVoiceCodec.Rate;
                if (testAcc > SidVoiceCodec.Rate / 4) testAcc = SidVoiceCodec.Rate / 4;      // a hitch: don't burst
                while (testAcc >= Frame) { testAcc -= Frame; Tone(frame); Process(frame, false, session); }
                return;
            }
            if (!clip) return;
            if (!Microphone.IsRecording(recDevice))       // unplugged, or Windows took it away
            {
                SidOnline.Log("voice: the microphone stopped recording");
                StopMic(Mic.Failed); restartAt = Time.unscaledTime + 1;
                return;
            }
            int pos = Microphone.GetPosition(recDevice), total = clip.samples;
            if (pos < 0 || total <= 0) return;
            int avail = (pos - readPos + total) % total;
            if (avail > total / 2) { readPos = (pos - frameLen + total) % total; avail = frameLen; }     // fell behind (a long frame): skip ahead
            while (avail >= frameLen)
            {
                Read(readPos, total);
                readPos = (readPos + frameLen) % total; avail -= frameLen;
                bool zero = true;
                for (int i = 0; i < raw.Length && zero; i++) zero = raw[i] == 0f;
                Resample(raw, frame);
                Process(frame, zero, session);
            }
        }

        void Read(int at, int total)
        {
            if (at + frameLen <= total) { clip.GetData(raw, at); return; }
            var a = new float[total - at]; var b = new float[frameLen - a.Length];
            clip.GetData(a, at); clip.GetData(b, 0);
            Array.Copy(a, raw, a.Length); Array.Copy(b, 0, raw, a.Length, b.Length);
        }

        static void Resample(float[] src, float[] dst)
        {
            if (src.Length == dst.Length) { Array.Copy(src, dst, dst.Length); return; }
            float ratio = src.Length / (float)dst.Length;
            if (ratio >= 1)
                for (int i = 0; i < dst.Length; i++)           // average each window: a gentle low-pass while shrinking
                {
                    int a = (int)(i * ratio), b = Mathf.Max(a + 1, (int)((i + 1) * ratio));
                    float sum = 0; for (int k = a; k < b && k < src.Length; k++) sum += src[k];
                    dst[i] = sum / (b - a);
                }
            else
                for (int i = 0; i < dst.Length; i++)
                {
                    float x = i * ratio; int a = (int)x; float t = x - a;
                    dst[i] = Mathf.Lerp(src[a], src[Mathf.Min(a + 1, src.Length - 1)], t);
                }
        }

        void Process(float[] f, bool zero, bool session)
        {
            var s = SidSave.Settings;
            float gain = Mathf.Clamp(s.micGain, 0, 2);
            if (gain != 1) for (int i = 0; i < f.Length; i++) f[i] *= gain;
            Level = SidVoiceCodec.Db(f, 0, f.Length);
            // a microphone Windows won't share delivers exact zeros; a real one never does for long
            silentFor = zero ? silentFor + 0.02f : 0;
            if (!zero && (State == Mic.Starting || State == Mic.Blocked)) State = Mic.Live;
            if (silentFor > 4 && State != Mic.Blocked) { State = Mic.Blocked; SidOnline.Log("voice: the microphone delivers only silence"); }
            bool open;
            if (s.micMuted || !s.voiceOn && !Testing) open = false;
            else if (!s.openMic) open = pttHeld;
            else
            {
                // echo guard: while a friend's voice plays loudly here, our mic must hear more than its echo to open
                float threshold = Mathf.Max(Threshold, SidVoiceSpeaker.LoudestRecentDb - 18f);
                if (Level > threshold) gateUntil = Time.unscaledTime + Hangover;
                open = Time.unscaledTime < gateUntil;
            }
            bool send = open && session;
            bool hear = open && Testing && Loopback;
            if ((send || hear) && !(Transmitting || GateOpen) && s.openMic && hasPreroll) Queue(preroll, send, hear);   // the start of the first word
            if (send || hear) Queue(f, send, hear);
            else if (packetFill > 0) Flush(Transmitting);
            Transmitting = send; GateOpen = open;
            Array.Copy(f, preroll, Frame); hasPreroll = true;
        }

        void Queue(float[] f, bool send, bool hear)
        {
            Array.Copy(f, 0, packet, packetFill, Frame);
            packetFill += Frame;
            if (packetFill >= PacketSamples) Emit(send, hear);
        }
        void Flush(bool send) { if (packetFill > 0) Emit(send, Testing && Loopback); }

        void Emit(bool send, bool hear)
        {
            var bytes = SidVoiceCodec.Encode(packet, packetFill, ref enc);
            packetFill = 0; seq++;
            if (send && SidNetPlayer.Local) { SidNetPlayer.Local.SendVoice(seq, bytes); Sent++; }
            if (hear)
            {
                if (!loop) loop = SidVoiceSpeaker.Listen(transform);
                loop.Push(seq, bytes);
            }
        }

        /// <summary>The test voice: a hummed vowel with syllables, about -18 dBFS.</summary>
        void Tone(float[] f)
        {
            for (int i = 0; i < f.Length; i++)
            {
                toneClock += 1f / SidVoiceCodec.Rate;
                float t = toneClock, syllable = 0.55f + 0.45f * Mathf.Sin(2 * Mathf.PI * 3.5f * t);
                float v = Mathf.Sin(2 * Mathf.PI * 180 * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * 360 * t) + 0.25f * Mathf.Sin(2 * Mathf.PI * 720 * t);
                f[i] = 0.12f * syllable * v;
            }
        }
    }
}
