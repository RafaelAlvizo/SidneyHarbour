using UnityEngine;

namespace SidneyHarbor
{
    /// <summary>A street or porch lamp that switches on at dusk.</summary>
    public class SidneyLamp : MonoBehaviour
    {
        public Light lightSource;
        public Renderer bulb;
        static MaterialPropertyBlock block;
        void OnEnable() { SidneyDayCycle.Lamps.Add(this); }
        void OnDisable() { SidneyDayCycle.Lamps.Remove(this); }
        public void Set(bool on, float night)
        {
            if (lightSource) { lightSource.enabled = on; lightSource.intensity = 2.3f * night; }
            if (bulb)
            {
                block ??= new MaterialPropertyBlock();
                bulb.GetPropertyBlock(block);
                block.SetColor("_EmissionColor", new Color(2.6f, 1.9f, 1.1f) * (on ? 1.6f : .15f));
                bulb.SetPropertyBlock(block);
            }
        }
    }
}
