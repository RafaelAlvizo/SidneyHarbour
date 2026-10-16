// Clear glazing for balconies and display cases.
// _Cull: Off for single-sided panes (the clear storefront glass cut from the old shop fronts); Back for the kit's
// balcony glass, which is modelled as back-to-back quad pairs: with Cull Off every pane drew twice (double opacity,
// and the two copies sorted against each other from frame to frame).
Shader "Sidney/Glass"
{
    Properties { _Color ("Tint", Color) = (0.7,0.85,0.88,0.22) _Glossiness ("Smoothness", Range(0,1)) = 0.95 [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Visible faces", Float) = 0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 200
        Cull [_Cull] ZWrite Off
        CGPROGRAM
        #pragma surface surf Standard alpha:premul
        #pragma target 3.0
        fixed4 _Color; half _Glossiness;
        struct Input { float3 viewDir; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            half f = pow(1 - saturate(abs(dot(normalize(IN.viewDir), float3(0,0,1)))), 3);
            o.Albedo = _Color.rgb * 0.6; o.Smoothness = _Glossiness; o.Metallic = 0;
            // Restrained reflections leave the display legible, including at oblique angles.
            o.Alpha = saturate(_Color.a + f * 0.18);
        }
        ENDCG
    }
}
