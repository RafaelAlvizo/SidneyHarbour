using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Makes the Restaurant &amp; Bar feel like a night out: the mirror ball turns and its sparkles drift over the
    /// walls, the stage cans sweep and change colour (their beams follow), two coloured lights circle over the dance floor,
    /// the floor and the sparkles breathe to a slow beat, the table candles flicker.  One per area (the room, the street
    /// front); it only runs while that area is active, so the room costs nothing while you're outside.</summary>
    public class SidRestaurantLights : MonoBehaviour
    {
        public Transform discoBall;
        public Transform[] cans = new Transform[0];         // stage cans: sweep around their built rotation
        public Renderer[] beams = new Renderer[0];          // the beam cone under each can (Sidney/Glow, _Color)
        public Renderer[] lenses = new Renderer[0];         // the can's lit lens (Sidney/Neon, _Color)
        public Light[] stageLights = new Light[0];          // spot lights in the rig: colour follows the cans
        public Light[] movers = new Light[0];               // coloured lights circling over the dance floor
        public Vector3 floorCentre; public float floorRadius = 1.6f;
        public Renderer[] beat = new Renderer[0];           // dance floor light and the mirror-ball sparkles: _Pulse
        public Renderer[] candles = new Renderer[0];        // candle halos (Sidney/Glow): _Pulse flicker
        public Light[] warm = new Light[0];                 // chandeliers and lanterns: a gentle candle-like flicker
        public float[] warmBase = new float[0];
        public float bpm = 112;

        static readonly int ColorId = Shader.PropertyToID("_Color"), PulseId = Shader.PropertyToID("_Pulse");
        static readonly Color[] Palette = { new Color(1f, 0.32f, 0.78f), new Color(0.58f, 0.36f, 1f), new Color(0.3f, 0.72f, 1f), new Color(1f, 0.62f, 0.32f) };
        Quaternion[] canBase = new Quaternion[0];
        MaterialPropertyBlock block;

        void OnEnable()
        {
            block = block ?? new MaterialPropertyBlock();
            if (canBase.Length != cans.Length) { canBase = new Quaternion[cans.Length]; for (int i = 0; i < cans.Length; i++) canBase[i] = cans[i] ? cans[i].localRotation : Quaternion.identity; }
        }

        static Color Cycle(float t)
        {
            float k = Mathf.Repeat(t, Palette.Length);
            int a = Mathf.FloorToInt(k); float f = Mathf.SmoothStep(0, 1, k - a);
            return Color.Lerp(Palette[a], Palette[(a + 1) % Palette.Length], f);
        }

        void Update()
        {
            float t = Time.time;
            float b = 1f - Mathf.Repeat(t * bpm / 60f, 1f); b = b * b * b;           // a soft thump on every beat
            if (discoBall) discoBall.Rotate(0, 22f * Time.deltaTime, 0, Space.World);
            for (int i = 0; i < cans.Length; i++)
            {
                if (!cans[i]) continue;
                float ph = i * 1.7f;
                cans[i].localRotation = canBase[i] * Quaternion.Euler(Mathf.Sin(t * 0.55f + ph) * 9f, Mathf.Sin(t * 0.37f + ph * 0.7f) * 16f, 0);
                var c = Cycle(t * 0.18f + i * 0.9f);
                if (i < beams.Length && beams[i])
                {
                    beams[i].GetPropertyBlock(block); block.SetColor(ColorId, c * (0.22f + 0.06f * b)); beams[i].SetPropertyBlock(block);
                }
                if (i < lenses.Length && lenses[i])
                {
                    lenses[i].GetPropertyBlock(block); block.SetColor(ColorId, c); lenses[i].SetPropertyBlock(block);
                }
            }
            for (int i = 0; i < stageLights.Length; i++)
                if (stageLights[i]) stageLights[i].color = Cycle(t * 0.18f + i * 2.7f);
            for (int i = 0; i < movers.Length; i++)
            {
                if (!movers[i]) continue;
                float a = t * 0.6f + i * Mathf.PI;
                movers[i].transform.position = floorCentre + new Vector3(Mathf.Cos(a) * floorRadius, 2.3f, Mathf.Sin(a) * floorRadius * 0.7f);
                movers[i].color = Cycle(t * 0.25f + i * 2f);
                movers[i].intensity = 1.5f + 0.5f * b;
            }
            for (int i = 0; i < beat.Length; i++)
            {
                if (!beat[i]) continue;
                beat[i].GetPropertyBlock(block); block.SetFloat(PulseId, 0.8f + 0.25f * b); beat[i].SetPropertyBlock(block);
            }
            for (int i = 0; i < candles.Length; i++)
            {
                if (!candles[i]) continue;
                float f = 0.85f + 0.1f * Mathf.Sin(t * 9.1f + i * 2.3f) + 0.06f * Mathf.Sin(t * 23.7f + i);
                candles[i].GetPropertyBlock(block); block.SetFloat(PulseId, f); candles[i].SetPropertyBlock(block);
            }
            for (int i = 0; i < warm.Length; i++)
                if (warm[i]) warm[i].intensity = (i < warmBase.Length ? warmBase[i] : 1f) * (0.96f + 0.04f * Mathf.Sin(t * 1.7f + i * 1.3f));
        }
    }
}
