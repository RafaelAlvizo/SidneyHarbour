// Character hair: alpha-tested two-sided strands with Kajiya-Kay style highlights
// running across the strands (strand direction = UV v axis).
Shader "Sidney/Hair"
{
    Properties
    {
        _MainTex ("Strands (RGB) + mask (A)", 2D) = "white" {}
        _Color ("Hair colour", Color) = (0.4, 0.28, 0.18, 1)
        _Cutoff ("Cutoff", Range(0,1)) = 0.4
        _Spec1 ("Primary highlight", Range(0,2)) = 0.16
        _Spec2 ("Secondary highlight", Range(0,2)) = 0.26
        _Shift ("Highlight shift", Range(-1,1)) = 0.12
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Cull Off
        LOD 300
        CGPROGRAM
        #pragma surface surf Hair alphatest:_Cutoff addshadow fullforwardshadows
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"
        sampler2D _MainTex; fixed4 _Color; half _Spec1, _Spec2, _Shift;
        struct Input { float2 uv_MainTex; float3 worldNormal; INTERNAL_DATA float facing : VFACE; };
        struct SurfaceOutputHair { fixed3 Albedo; fixed3 Normal; half3 Emission; half Alpha; half Occlusion; float3 Strand; };

        half4 LightingHair (SurfaceOutputHair s, half3 viewDir, UnityGI gi)
        {
            half3 L = gi.light.dir; half3 N = s.Normal; half3 V = viewDir;
            half3 H = normalize(L + V);
            float3 T = normalize(s.Strand);
            half diff = saturate(dot(N, L) * 0.6 + 0.4);
            float3 T1 = normalize(T + N * _Shift);
            float3 T2 = normalize(T - N * _Shift * 1.6);
            float d1 = dot(T1, H), d2 = dot(T2, H);
            half s1 = pow(saturate(sqrt(1 - d1 * d1)), 90) * _Spec1;
            half s2 = pow(saturate(sqrt(1 - d2 * d2)), 22) * _Spec2;
            half att = saturate(dot(N, L) + 0.3);
            half3 col = s.Albedo * gi.light.color * diff + gi.light.color * (s1 + s2 * s.Albedo * 1.4) * att;
            col += s.Albedo * gi.indirect.diffuse * s.Occlusion;
            return half4(col, s.Alpha);
        }
        void LightingHair_GI (SurfaceOutputHair s, UnityGIInput data, inout UnityGI gi)
        {
            gi = UnityGlobalIllumination(data, s.Occlusion, s.Normal);
        }
        void surf (Input IN, inout SurfaceOutputHair o)
        {
            fixed4 t = tex2D(_MainTex, IN.uv_MainTex);
            o.Albedo = _Color.rgb * (t.r * 1.15);
            o.Alpha = t.a;
            o.Normal = float3(0, 0, IN.facing > 0 ? 1 : -1);
            o.Strand = WorldNormalVector(IN, float3(0, 1, 0));
            // roots are darker / occluded
            o.Occlusion = lerp(0.55, 1.0, saturate(IN.uv_MainTex.y < 0.85 ? 1 : (1 - IN.uv_MainTex.y) * 6));
            o.Emission = 0;
        }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Cutout/Diffuse"
}
