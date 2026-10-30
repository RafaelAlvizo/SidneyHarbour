using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>One voice coming out of the world: a remote player's, at their avatar's head, or (the settings window's
    /// "hear yourself") your own, unplaced.  Packets are decoded into a short jitter buffer (playback starts with 60 ms
    /// in hand, and skips ahead rather than lagging past 300 ms); the audio thread resamples it to the output rate.
    /// Unity places the sound: the AudioSource plays a constant "carrier" that the 3D panner shapes, and
    /// OnAudioFilterRead multiplies the voice into it.  Loudness is ours (<see cref="SidVoice.Falloff"/>, measured from your
    /// player rather than the camera), so a voice dies away exactly at the voice range.</summary>
    [RequireComponent(typeof(AudioSource))]
    public class SidVoiceSpeaker : MonoBehaviour
    {
        const int Ring = SidVoiceCodec.Rate;                       // one second
        const int Prebuffer = SidVoiceCodec.Frame * 3;            // 60 ms
        const int MaxBuffered = SidVoiceCodec.Rate * 3 / 10;      // 300 ms
        static AudioClip carrier;
        public static readonly List<SidVoiceSpeaker> All = new List<SidVoiceSpeaker>();

        SidNetPlayer owner; bool placed;
        readonly float[] ring = new float[Ring];
        readonly float[] decoded = new float[SidVoiceCodec.MaxPacket * 2];
        readonly object gate = new object();
        int write, read, buffered; double frac, step; bool playing;
        volatile float target; float current;
        ushort lastSeq; bool haveSeq; float lastPacket = -9;

        /// <summary>Packets are arriving (the speaker is talking).</summary>
        public bool Talking => Time.unscaledTime - lastPacket < 0.3f;
        /// <summary>How loud this voice is here now (0..2: distance, your volumes and mutes).</summary>
        public float Gain => target;
        /// <summary>The last packet's loudness as played here (dBFS).</summary>
        public float HeardDb { get; private set; } = -90;
        /// <summary>The loudest voice played here in the last moment (the open-mic echo guard reads it).</summary>
        public static float LoudestRecentDb
        {
            get
            {
                float db = -90;
                foreach (var s in All) if (s && s.placed && Time.unscaledTime - s.lastPacket < 0.2f) db = Mathf.Max(db, s.HeardDb);
                return db;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { All.Clear(); carrier = null; }

        /// <summary>A remote player's voice, at their head.</summary>
        public static SidVoiceSpeaker Attach(SidNetPlayer p)
        {
            var go = new GameObject("Voice");
            go.transform.SetParent(p.transform, false); go.transform.localPosition = Vector3.up * 1.55f;
            var sp = go.AddComponent<SidVoiceSpeaker>();
            sp.owner = p; sp.Setup(true);
            SidOnline.Log("voice: hearing " + p.PlayerName);
            return sp;
        }
        /// <summary>Your own voice played back to you (settings window).</summary>
        public static SidVoiceSpeaker Listen(Transform parent)
        {
            var go = new GameObject("Voice loopback"); go.transform.SetParent(parent, false);
            var sp = go.AddComponent<SidVoiceSpeaker>();
            sp.Setup(false);
            return sp;
        }

        void Setup(bool spatial)
        {
            placed = spatial;
            int rate = AudioSettings.outputSampleRate;
            step = SidVoiceCodec.Rate / (double)rate;
            if (!carrier || carrier.frequency != rate)
            {
                carrier = AudioClip.Create("Voice carrier", rate, 1, rate, false);
                var ones = new float[rate]; for (int i = 0; i < rate; i++) ones[i] = 1f;
                carrier.SetData(ones, 0);
            }
            var src = GetComponent<AudioSource>();
            src.clip = carrier; src.loop = true; src.playOnAwake = false; src.volume = 1; src.priority = 0;
            src.spatialBlend = spatial ? 1 : 0; src.dopplerLevel = 0; src.spread = 60;
            src.rolloffMode = AudioRolloffMode.Custom;               // flat: Unity only pans, the loudness is ours
            src.SetCustomCurve(AudioSourceCurveType.CustomRolloff, AnimationCurve.Constant(0, 1, 1));
            src.minDistance = 1; src.maxDistance = 1000;
            src.ignoreListenerPause = true; src.bypassReverbZones = true;
            src.Play();
            All.Add(this);
        }

        void OnDestroy()
        {
            All.Remove(this);
            var src = GetComponent<AudioSource>(); if (src) src.Stop();
        }

        void Update()
        {
            if (placed && !owner) { Destroy(gameObject); return; }
            RefreshVolume();
        }

        void RefreshVolume()
        {
            if (placed && !owner) { target = 0; return; }
            float g;
            if (placed)
            {
                var me = SidPlayer.I; var game = SidGame.I;
                string id = owner.SocialId;
                if (!me || !game || !game.Started || SidSocial.MutesVoice(id)) g = 0;
                else g = SidVoice.Falloff(Vector3.Distance(me.transform.position, owner.transform.position), SidVoice.Range) * SidSave.Settings.voice * SidSocial.VolumeOf(id);
            }
            else g = SidSave.Settings.voice;
            target = g;
        }

        /// <summary>Refresh every active remote voice and the settings loopback in the slider callback itself.</summary>
        public static void ApplySettings()
        {
            for (int i = All.Count - 1; i >= 0; i--)
                if (All[i]) All[i].RefreshVolume();
        }

        /// <summary>A packet arrived (main thread).  Late or repeated ones are dropped; after a pause the buffer starts
        /// afresh, so every sentence begins with the same short delay.</summary>
        public void Push(ushort seq, byte[] data)
        {
            if (haveSeq && Time.unscaledTime - lastPacket < 2f && (short)(seq - lastSeq) <= 0) return;
            bool fresh = Time.unscaledTime - lastPacket > 0.5f;
            lastSeq = seq; haveSeq = true; lastPacket = Time.unscaledTime;
            int n = SidVoiceCodec.Decode(data, decoded);
            if (n == 0) return;
            HeardDb = SidVoiceCodec.Db(decoded, 0, n) + 20f * Mathf.Log10(Mathf.Max(target, 1e-4f));
            lock (gate)
            {
                if (fresh) { read = write; buffered = 0; playing = false; frac = 0; }
                for (int i = 0; i < n; i++) { ring[write] = decoded[i]; write = (write + 1) % Ring; }
                buffered += n;
                if (buffered > MaxBuffered)
                {
                    int drop = buffered - Prebuffer;
                    read = (read + drop) % Ring; buffered -= drop;
                }
            }
        }

        // audio thread: data holds the carrier as Unity placed it (or plain 1s); multiply the voice in
        void OnAudioFilterRead(float[] data, int channels)
        {
            float tgt = target, g = current;
            lock (gate)
            {
                for (int i = 0; i < data.Length; i += channels)
                {
                    float v = 0;
                    if (!playing && buffered >= Prebuffer) playing = true;
                    if (playing)
                    {
                        if (buffered < 2) playing = false;          // ran dry: wait for the next packets
                        else
                        {
                            int a = read, b = (read + 1) % Ring;
                            v = ring[a] + (ring[b] - ring[a]) * (float)frac;
                            frac += step;
                            while (frac >= 1) { frac -= 1; read = (read + 1) % Ring; buffered--; }
                        }
                    }
                    g += (tgt - g) * 0.002f;                         // no clicks when the volume moves
                    v *= g;
                    for (int c = 0; c < channels; c++) data[i + c] *= v;
                }
            }
            current = g;
        }
    }
}
