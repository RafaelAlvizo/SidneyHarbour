using UnityEngine;

namespace SidneyHarbor
{
    /// <summary>A street or porch lamp that switches on at dusk.  Night lighting pass (Nov 2026): the lamp glows warm from
    /// dusk on whether or not its real light is one of the nearest few (so a street reads as a line of lamps all the way
    /// down, not as a few lit posts and dark ones); its real light eases in and out instead of popping, and a street lamp
    /// is brighter and wider than a porch or door lantern.  <see cref="SidneyDayCycle.UpdateLamps"/> sets the targets
    /// once a second; <see cref="SidneyDayCycle.TickLamps"/> eases towards them every frame.</summary>
    public class SidneyLamp : MonoBehaviour
    {
        public Light lightSource;
        public Renderer bulb;
        static MaterialPropertyBlock block;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        /// <summary>Real-light intensity at full night: a street lamp (range 9 m or more) lights the road and both
        /// pavements; a door or porch lantern only its doorstep.</summary>
        public const float StreetPeak = 1.75f, PorchPeak = 2.0f;
        /// <summary>A warm "heritage" white: cosy, but light enough that lawns stay green and faces keep their colour
        /// (amber turned lit grass acid yellow).  Door, porch and sign lights keep the colour their producer gave them.</summary>
        public static readonly Color StreetColor = new Color(1f, 0.83f, 0.63f);
        static readonly int GlowId = Shader.PropertyToID("_SidneyLampGlow");
        static Material haloMat; static Mesh haloMesh; static bool haloLoaded;

        internal float current, target;
        float baseRange = -1;
        float glowShown = -1;

        public bool IsStreet => lightSource && (baseRange > 0 ? baseRange : lightSource.range) >= 9f;
        public float Peak => IsStreet ? StreetPeak : PorchPeak;

        void OnEnable() { SidneyDayCycle.Lamps.Add(this); }
        void OnDisable() { SidneyDayCycle.Lamps.Remove(this); }

        void Prepare()
        {
            if (baseRange >= 0 || !lightSource) return;
            baseRange = lightSource.range;
            // a little more reach and a softer, warmer colour than the first pass (the pools of light meet along a street)
            if (baseRange >= 9f) { lightSource.range = Mathf.Max(baseRange, 16f); lightSource.color = StreetColor; }
            lightSource.shadows = LightShadows.None;
        }

        /// <summary>Old entry point (editor renders): on/off at once for this night factor.</summary>
        public void Set(bool on, float night)
        {
            float glow = SidneyDayCycle.LampGlow(night);
            target = current = on ? Peak * glow : 0;
            Apply(glow);
        }

        internal void Aim(float intensity, float glow) { target = intensity; Glow(glow); if (glow > 0) Halo(); }

        /// <summary>Every street lamp's glow seen from afar (Sidney/LampHalo, Resources/Fx/M_LampHalo): made once, the
        /// first evening; its strength is the global lamp glow, so it costs nothing to keep.</summary>
        void Halo()
        {
            if (haloDone || !IsStreet) return;
            haloDone = true;
            if (!haloLoaded)
            {
                haloLoaded = true;
                haloMat = Resources.Load<Material>("Fx/M_LampHalo");
                if (haloMat && !(haloMat.shader && haloMat.shader.isSupported)) haloMat = null;
                haloMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            }
            if (!haloMat || !haloMesh) return;
            var go = new GameObject("Lamp halo");
            go.transform.SetParent(lightSource.transform, false);
            go.transform.localScale = Vector3.one * 6f;          // only the culling bounds: the shader sizes the quad
            go.AddComponent<MeshFilter>().sharedMesh = haloMesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = haloMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }
        bool haloDone;

        /// <summary>The global strength of the lamp halos (all lamps share it).</summary>
        internal static void SetGlobalGlow(float glow) => Shader.SetGlobalFloat(GlowId, glow);

        /// <summary>Ease the real light towards its target (per frame); true while it still moves or shines.</summary>
        internal bool Ease(float step)
        {
            current = Mathf.MoveTowards(current, target, step);
            ApplyLight();
            return current > 0 || target > 0;
        }

        void Apply(float glow) { ApplyLight(); Glow(glow); }

        void ApplyLight()
        {
            if (!lightSource) return;
            Prepare();
            bool on = current > 0.01f;
            if (lightSource.enabled != on) lightSource.enabled = on;
            if (on) lightSource.intensity = current;
        }

        /// <summary>The lantern glass: lit from dusk for every lamp in town (independent of the real-light budget).</summary>
        void Glow(float glow)
        {
            if (!bulb || Mathf.Abs(glow - glowShown) < 0.01f) return;
            glowShown = glow;
            block ??= new MaterialPropertyBlock();
            bulb.GetPropertyBlock(block);
            block.SetColor(EmissionId, new Color(2.6f, 1.9f, 1.1f) * Mathf.Lerp(0.15f, 1.6f, glow));
            bulb.SetPropertyBlock(block);
        }
    }
}
