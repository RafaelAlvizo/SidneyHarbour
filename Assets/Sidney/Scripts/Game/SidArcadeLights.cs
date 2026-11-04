using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Makes the Harbor Arcade feel switched on: every cabinet's attract screen flips through its loop
    /// (a 4 x 2 sheet of frames, Sidney/Neon via _MainTex_ST), the neon tubes breathe and now and then flicker, and the
    /// coloured accent lights follow them.  One per area (the room, the street front); it only runs while that area is
    /// active, so the room costs nothing while you're outside.</summary>
    public class SidArcadeLights : MonoBehaviour
    {
        public Renderer[] screens = new Renderer[0];
        public float[] screenPhase = new float[0];
        public float screenFps = 5f;
        public Renderer[] neon = new Renderer[0];          // tubes and glow cards: _Pulse
        public Light[] lights = new Light[0];              // accent lights: intensity follows the neon
        public float[] lightBase = new float[0];

        const int Cols = 4, Rows = 2;
        static readonly int ST = Shader.PropertyToID("_MainTex_ST"), Pulse = Shader.PropertyToID("_Pulse");
        MaterialPropertyBlock block;

        void OnEnable() { block = block ?? new MaterialPropertyBlock(); }

        void Update()
        {
            float t = Time.time;
            for (int i = 0; i < screens.Length; i++)
            {
                var r = screens[i]; if (!r) continue;
                float ph = i < screenPhase.Length ? screenPhase[i] : i * 0.37f;
                int f = Mathf.FloorToInt(t * screenFps + ph * 8) % (Cols * Rows);
                int c = f % Cols, row = f / Cols;
                r.GetPropertyBlock(block);
                block.SetVector(ST, new Vector4(1f / Cols, 1f / Rows, c / (float)Cols, 1f - (row + 1f) / Rows));
                // a CRT never sits perfectly still
                block.SetFloat(Pulse, 0.96f + 0.04f * Mathf.Sin(t * 17f + ph * 40f));
                r.SetPropertyBlock(block);
            }
            float breathe = 0.9f + 0.1f * Mathf.Sin(t * 1.3f);
            for (int i = 0; i < neon.Length; i++)
            {
                var r = neon[i]; if (!r) continue;
                // each tube gets an occasional quick flicker of its own
                float k = Mathf.Repeat(t * 0.21f + i * 0.618f, 1f);
                float flick = k > 0.985f ? (Mathf.Sin(t * 90f + i) > 0 ? 1f : 0.55f) : 1f;
                r.GetPropertyBlock(block);
                block.SetFloat(Pulse, breathe * flick);
                r.SetPropertyBlock(block);
            }
            for (int i = 0; i < lights.Length; i++)
                if (lights[i]) lights[i].intensity = (i < lightBase.Length ? lightBase[i] : 1f) * (0.92f + 0.08f * Mathf.Sin(t * 1.3f + i));
        }
    }
}
