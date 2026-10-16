// Clear glazing for balconies and display cases.
Shader "Sidney/Glass"
{
    Properties { _Color ("Tint", Color) = (0.7,0.85,0.88,0.22) _Glossiness ("Smoothness", Range(0,1)) = 0.95 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        LOD 200
        Cull Off ZWrite Off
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
