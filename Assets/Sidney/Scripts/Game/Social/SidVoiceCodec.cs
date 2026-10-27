using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The voice chat codec: 16 kHz mono, IMA ADPCM (4 bits a sample, 64 kbit/s while someone talks, nothing
    /// while they don't).  A packet is one block: the encoder's state (predictor, step index) followed by the packed
    /// samples, so every packet decodes on its own and a lost one costs only its 40 ms.  No native plugin is needed,
    /// which keeps voice working the same over Relay and on a LAN.</summary>
    public static class SidVoiceCodec
    {
        public const int Rate = 16000;
        /// <summary>Samples in one 20 ms frame (the unit the voice gate works in).</summary>
        public const int Frame = Rate / 50;
        public const int FramesPerPacket = 2;
        const int Header = 3;
        /// <summary>The largest packet the host accepts.</summary>
        public const int MaxPacket = Header + Frame * FramesPerPacket / 2;

        static readonly int[] IndexTable = { -1, -1, -1, -1, 2, 4, 6, 8, -1, -1, -1, -1, 2, 4, 6, 8 };
        static readonly int[] StepTable =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118,
            130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060,
            1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484,
            7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767
        };

        /// <summary>The encoder's running state (one per microphone).</summary>
        public struct State { public int predictor, index; }

        /// <summary>Encode <paramref name="count"/> samples (an even number, -1..1) into a new packet.</summary>
        public static byte[] Encode(float[] samples, int count, ref State st)
        {
            count &= ~1;
            var o = new byte[Header + count / 2];
            o[0] = (byte)(st.predictor & 0xFF); o[1] = (byte)((st.predictor >> 8) & 0xFF); o[2] = (byte)st.index;
            for (int i = 0; i < count; i += 2)
            {
                int lo = EncodeOne(ToShort(samples[i]), ref st), hi = EncodeOne(ToShort(samples[i + 1]), ref st);
                o[Header + i / 2] = (byte)(lo | (hi << 4));
            }
            return o;
        }

        /// <summary>Samples in a packet (0 when it isn't one).</summary>
        public static int Samples(byte[] packet) => packet == null || packet.Length <= Header || packet.Length > MaxPacket ? 0 : (packet.Length - Header) * 2;

        /// <summary>Decode a packet into <paramref name="into"/> (at least <see cref="Samples"/> long); returns the count.</summary>
        public static int Decode(byte[] packet, float[] into)
        {
            int n = Samples(packet);
            if (n == 0 || into.Length < n) return 0;
            int predictor = (short)(packet[0] | (packet[1] << 8)), index = Mathf.Clamp(packet[2], 0, 88);
            for (int i = 0; i < n; i++)
            {
                int b = packet[Header + i / 2], code = (i & 1) == 0 ? b & 0x0F : b >> 4;
                int step = StepTable[index], delta = step >> 3;
                if ((code & 4) != 0) delta += step;
                if ((code & 2) != 0) delta += step >> 1;
                if ((code & 1) != 0) delta += step >> 2;
                predictor = Mathf.Clamp((code & 8) != 0 ? predictor - delta : predictor + delta, short.MinValue, short.MaxValue);
                index = Mathf.Clamp(index + IndexTable[code], 0, 88);
                into[i] = predictor / 32768f;
            }
            return n;
        }

        static int EncodeOne(int sample, ref State st)
        {
            int step = StepTable[st.index], diff = sample - st.predictor, code = 0;
            if (diff < 0) { code = 8; diff = -diff; }
            int delta = step >> 3;
            if (diff >= step) { code |= 4; diff -= step; delta += step; }
            if (diff >= step >> 1) { code |= 2; diff -= step >> 1; delta += step >> 1; }
            if (diff >= step >> 2) { code |= 1; delta += step >> 2; }
            st.predictor = Mathf.Clamp((code & 8) != 0 ? st.predictor - delta : st.predictor + delta, short.MinValue, short.MaxValue);
            st.index = Mathf.Clamp(st.index + IndexTable[code], 0, 88);
            return code;
        }

        /// <summary>Float to 16-bit with a soft knee above 0.8 (a shout bends instead of crackling).</summary>
        static int ToShort(float v)
        {
            float a = Mathf.Abs(v);
            if (a > 0.8f) a = 0.8f + 0.2f * (float)System.Math.Tanh((a - 0.8f) / 0.2f);
            return (int)(Mathf.Sign(v) * Mathf.Min(a, 1f) * 32767f);
        }

        /// <summary>Loudness of a block in dBFS (-90 for silence).</summary>
        public static float Db(float[] s, int offset, int count)
        {
            double sum = 0;
            for (int i = 0; i < count; i++) { float v = s[offset + i]; sum += v * v; }
            double rms = count > 0 ? System.Math.Sqrt(sum / count) : 0;
            return rms < 3e-5 ? -90f : 20f * (float)System.Math.Log10(rms);
        }
    }
}
