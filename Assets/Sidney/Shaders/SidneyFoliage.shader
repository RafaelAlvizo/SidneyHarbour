// Two-sided alpha-tested foliage with wind sway (vertex alpha = sway weight)
// and a soft translucency term so leaves glow when back-lit.
Shader "Sidney/Foliage"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo (A = mask)", 2D) = "white" {}
        _Cutoff ("Cutoff", Range(0,1)) = 0.45
        _Wind ("Wind strength", Range(0,1)) = 0.35
        _Translucency ("Translucency", Range(0,1)) = 0.35
        _Glossiness ("Smoothness", Range(0,1)) = 0.25
        [HideInInspector] _SidneyFoliageClip ("Near-lens foliage clipping", Float) = 0
        [HideInInspector] _SidneyStaticFoliage ("Static indoor foliage", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" "IgnoreProjector"="True" }
        Cull Off
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard alphatest:_Cutoff addshadow fullforwardshadows vertex:vert
        #pragma target 3.5
        #pragma multi_compile_instancing
        sampler2D _MainTex; fixed4 _Color; half _Wind, _Translucency, _Glossiness;
        half _SidneyWind, _SidneyNight;
        float _SidneyFoliageClip, _SidneyStaticFoliage;
        // Point and click play (SidCamera): the player seen from above.  xyz = the player, w = how wide (m) the leaves
        // between the lens and the player open up round them; w = 0 (every other view) leaves the foliage whole.
        float4 _SidneyPovFocus;
        struct Input { float2 uv_MainTex; float4 color : COLOR; float3 worldPos; float facing : VFACE; };
        void vert (inout appdata_full v)
        {
            float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
            float w = v.color.a * (_Wind + _SidneyWind) * 0.12 * (1 - saturate(_SidneyStaticFoliage));
            float t = _Time.y;
            float sway = sin(t * 1.3 + wp.x * 0.35 + wp.z * 0.21) + 0.5 * sin(t * 3.1 + wp.x * 1.3 + wp.y);
            float flutter = sin(t * 7.0 + dot(wp, float3(4.1, 3.3, 2.7))) * 0.25;
            float3 offs = float3(sway + flutter, flutter * 0.4, sway * 0.6 + flutter) * w;
            v.vertex.xyz += mul((float3x3)unity_WorldToObject, offs);
        }
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            #if !defined(UNITY_PASS_SHADOWCASTER)
            if (_SidneyFoliageClip > 0.5) clip(distance(IN.worldPos, _WorldSpaceCameraPos) - 0.35);
            if (_SidneyPovFocus.w > 0.01)
            {
                // a cone from the lens to the player: the hole keeps one size on screen however near the leaves are
                // (shadows are untouched: the tree still shades the path)
                float3 axis = _SidneyPovFocus.xyz - _WorldSpaceCameraPos;
                float len = max(length(axis), 0.001); axis /= len;
                float3 rel = IN.worldPos - _WorldSpaceCameraPos;
                float along = dot(rel, axis);
                if (along > 0 && along < len - 0.3) clip(length(rel - axis * along) - _SidneyPovFocus.w * along / len);
            }
            #endif
            // Indoor plants use the same atlas and colour treatment, but a small positive mip bias keeps
            // densely overlapping cutout cards from crawling as the interior camera moves.
            fixed4 c = tex2Dbias(_MainTex, float4(IN.uv_MainTex, 0, saturate(_SidneyStaticFoliage) * 0.35));
            half3 tint = IN.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            tint = GammaToLinearSpace(tint);
            #endif
            half3 a = c.rgb * _Color.rgb * tint;
            // cozy grade: brighter, juicier greens
            half3 g = sqrt(max(a, 0)); half L = dot(g, half3(0.299, 0.587, 0.114));
            g = saturate(lerp(L.xxx, g, 1.35) + (0.12 + 0.88 * L - L));
            o.Albedo = g * g;
            // trees carry canopy-shaped custom normals, so both faces share the outward normal
            o.Normal = float3(0, 0, 1);
            o.Smoothness = _Glossiness;
            o.Occlusion = 1;
            half back = saturate(dot(normalize(IN.worldPos - _WorldSpaceCameraPos), _WorldSpaceLightPos0.xyz));
            o.Emission = o.Albedo * (_Translucency * (0.22 + 0.4 * back) + ShadeSH9(half4(0, 1, 0, 1)) * 0.25) * (1 - _SidneyNight * 0.75);
            o.Alpha = c.a;
        }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Cutout/Diffuse"
}
