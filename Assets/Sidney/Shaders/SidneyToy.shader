// Toy-like character shading: vertex colour x tint, a soft two-tone light ramp with warm,
// colourful shadows, a gentle rim and soft sky fill.  Forward rendered.
Shader "Sidney/Toy"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Shadow ("Shadow tint", Color) = (0.78, 0.70, 0.86, 1)
        _Rim ("Rim", Range(0,1)) = 0.28
        _Gloss ("Gloss", Range(0,1)) = 0.12
        _RampLo ("Light ramp start", Range(-1,1)) = -0.05
        _RampHi ("Light ramp end", Range(-1,1)) = 0.28
        // a home's painted walls and boards (SidHome.ApplyPaint): the tint replaces the vertex colour instead of
        // multiplying it; with a base brightness the boards keep their darker joints
        _Paint ("Painted over", Range(0,1)) = 0
        _PaintLum ("Base brightness (0 = flat)", Float) = 0
        _PaintGain ("Against the warm light", Vector) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Toy fullforwardshadows addshadow exclude_path:deferred exclude_path:prepass
        #pragma target 3.0
        #include "UnityPBSLighting.cginc"
        fixed4 _Color, _Shadow; half _Rim, _Gloss, _RampLo, _RampHi, _Paint; float _PaintLum; float4 _PaintGain;
        half _SidneyNight;
        struct Input { float4 color : COLOR; float3 viewDir; };

        half4 LightingToy (SurfaceOutput s, half3 viewDir, UnityGI gi)
        {
            half nl = dot(s.Normal, gi.light.dir);
            half ramp = smoothstep(_RampLo, _RampHi, nl);
            half3 lit = s.Albedo * gi.light.color * ramp;
            half3 shadowCol = s.Albedo * _Shadow.rgb * (1 - ramp) * length(gi.light.color) * 0.35;
            half3 h = normalize(gi.light.dir + viewDir);
            half spec = smoothstep(0.92, 0.97, dot(s.Normal, h)) * _Gloss * ramp;
            half rim = pow(1 - saturate(dot(s.Normal, viewDir)), 3) * _Rim;
            half3 amb = s.Albedo * gi.indirect.diffuse * 1.15;
            return half4(lit + shadowCol + spec * gi.light.color + amb + rim * s.Albedo * (0.6 + 0.4 * (1 - _SidneyNight)), 1);
        }
        inline void LightingToy_GI (SurfaceOutput s, UnityGIInput data, inout UnityGI gi) { gi = UnityGlobalIllumination(data, 1.0, s.Normal); }

        void surf (Input IN, inout SurfaceOutput o)
        {
            half3 vc = IN.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            vc = GammaToLinearSpace(vc);
            #endif
            half shade = _PaintLum > 0.0001 ? dot(vc, half3(0.2126, 0.7152, 0.0722)) / _PaintLum : 1;
            o.Albedo = lerp(vc * _Color.rgb, saturate(_Color.rgb * shade) * _PaintGain.rgb, _Paint);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
