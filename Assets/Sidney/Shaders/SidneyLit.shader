// Sidney Harbour cozy surface shader.
// Photographic textures are flattened into soft painted colour: the texture's average
// colour (its smallest mip) becomes the base, and only a gentle, colourless hint of the
// original detail survives.  Colours are then lifted and saturated into a bright pastel
// palette, shadows get a soft sky-coloured fill and edges a warm rim, for a calm,
// toy-town look (think Animal Crossing rather than photo-real).
// Vertex colour RGB (sRGB) tints the albedo (paint colours), alpha = baked ambient occlusion.
Shader "Sidney/Lit"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0,2)) = 1
        _Glossiness ("Smoothness", Range(0,1)) = 0.2
        _Metallic ("Metallic", Range(0,1)) = 0
        _AOStrength ("Vertex AO", Range(0,1)) = 1
        _Wetness ("Wetness", Range(0,1)) = 0
        _EmissionColor ("Emission", Color) = (0,0,0,1)
        _NightOnly ("Emission only at night", Float) = 0
        _MacroTex ("Macro variation noise", 2D) = "gray" {}
        _Macro ("Macro variation", Range(0,1)) = 0
        _CozyColor ("Cozy palette colour (A = weight)", Color) = (1,1,1,0)
        _Detail ("Texture detail kept", Range(0,1)) = 0.28
        _Lift ("Brightness lift", Range(0,0.6)) = 0.2
        _Sat ("Saturation", Range(0,2)) = 1.25
        _Fill ("Soft shadow fill", Range(0,1)) = 0.22
        _Rim ("Warm rim", Range(0,1)) = 0.14
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Visible faces", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        Cull [_Cull]
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.5
        #pragma multi_compile_instancing
        sampler2D _MainTex, _BumpMap, _MacroTex;
        fixed4 _Color, _EmissionColor, _CozyColor;
        half _BumpScale, _Glossiness, _Metallic, _AOStrength, _Wetness, _NightOnly, _Macro;
        half _Detail, _Lift, _Sat, _Fill, _Rim;
        half _SidneyNight;       // global 0 = day, 1 = night (set by the day cycle)
        half _SidneyRain;        // global rain wetness
        struct Input { float2 uv_MainTex; float4 color : COLOR; float3 worldPos; float3 viewDir; float3 worldNormal; float facing : VFACE; INTERNAL_DATA };

        half Luma(half3 c) { return dot(c, half3(0.299, 0.587, 0.114)); }

        // perceptual (gamma-ish) space pastel grade: saturate, then lift the darks
        half3 Cozy(half3 lin)
        {
            half3 g = sqrt(max(lin, 0));
            half L = Luma(g);
            g = lerp(L.xxx, g, _Sat);
            half L2 = _Lift + (1 - _Lift) * L;
            g = saturate(g + (L2 - L));
            return g * g;
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.uv_MainTex;
            half3 t = tex2D(_MainTex, uv).rgb;
            half3 avg = tex2Dlod(_MainTex, float4(uv, 0, 12)).rgb;          // whole-texture average
            half detail = Luma(clamp(t / max(avg, 0.03), 0.35, 1.8));
            half3 tint = IN.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            tint = GammaToLinearSpace(tint);
            #endif
            half3 base = avg * _Color.rgb;
            base = lerp(base, _CozyColor.rgb, _CozyColor.a) * tint;
            if (_Macro > 0)
            {
                // soft, large patches of colour variation (like a painted lawn)
                half m1 = tex2D(_MacroTex, IN.worldPos.xz / 61.0).r;
                half m2 = tex2D(_MacroTex, IN.worldPos.xz / 17.0 + 0.37).r;
                half m = m1 * 0.65 + m2 * 0.35;
                base *= lerp(1, 0.88 + 0.24 * m, _Macro);
                base = lerp(base, base * half3(1.08, 1.04, 0.8), saturate((0.5 - m1) * 2) * _Macro * 0.5);
            }
            half3 alb = Cozy(base) * lerp(1, detail, _Detail);
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, uv), _BumpScale * 0.35);
            o.Normal *= IN.facing >= 0 ? 1 : -1;
            half3 wn = WorldNormalVector(IN, o.Normal);
            half wet = saturate(max(_Wetness, _SidneyRain * saturate(wn.y)));
            alb *= lerp(1, 0.75, wet);
            o.Albedo = alb;
            o.Smoothness = lerp(min(_Glossiness, 0.45), 0.8, wet);
            o.Metallic = _Metallic * 0.5;
            o.Occlusion = lerp(1, IN.color.a, _AOStrength * 0.6);
            // soft fill so shadows stay colourful, and a warm rim that rounds the shapes
            half day = 1 - _SidneyNight;
            half ndv = saturate(dot(normalize(IN.viewDir), half3(0, 0, 1)));
            half rim = pow(1 - ndv, 3);
            half3 sky = ShadeSH9(half4(wn, 1));
            half3 fill = alb * sky * _Fill * (0.35 + 0.65 * day);
            half3 rimC = alb * half3(1.0, 0.86, 0.68) * rim * _Rim * (0.3 + 0.7 * day);
            o.Emission = fill + rimC + _EmissionColor.rgb * lerp(1, _SidneyNight, _NightOnly);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
