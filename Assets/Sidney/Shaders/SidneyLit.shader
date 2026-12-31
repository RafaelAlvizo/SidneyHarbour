// Sidney Harbour cozy surface shader.
// Photographic textures are flattened into soft painted colour: the texture's average
// colour (its smallest mip) becomes the base, and only a gentle, colourless hint of the
// original detail survives.  Colours are then lifted and saturated into a bright pastel
// palette, shadows get a soft sky-coloured fill and edges a warm rim, for a calm,
// toy-town look (think Animal Crossing rather than photo-real).
// Vertex colour RGB (sRGB) tints the albedo (paint colours), alpha = baked ambient occlusion.
// An alpha over 1 (the ambient occlusion + 2) is a colour a player gave their house (SidHouseFront): the finished colour itself.
// Update 2.0 rain: surfaces get wet from the lagged _SidneyWet (dries slowly after a shower, set by
// SidWeather), scaled by _WetResponse (lawns and leaves darken a little but never turn glossy) and
// never below the town (the rooms are all below y -28) or inside the dry boxes (the walk-in
// cottage).  Only materials with _Puddles > 0 (streets, pavements, paths) collect small puddles on
// level ground, which grow with _SidneyPuddle, ripple while it rains and shrink as it dries.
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
        _WetResponse ("Rain wetness response", Range(0,1)) = 1
        _Puddles ("Rain puddles (streets, pavements, paths)", Range(0,1)) = 0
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
        [HideInInspector] _SidneyFoliageClip ("Near-lens foliage clipping", Float) = 0
        [HideInInspector] _DyeFrom1 ("Own colour", Vector) = (0,0,0,0)
        [HideInInspector] _DyeTo1 ("Given colour", Vector) = (0,0,0,0)
        [HideInInspector] _DyeFrom2 ("Own second colour", Vector) = (0,0,0,0)
        [HideInInspector] _DyeTo2 ("Given second colour", Vector) = (0,0,0,0)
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
        #include "SidneyDye.cginc"
        sampler2D _MainTex, _BumpMap, _MacroTex;
        fixed4 _Color, _EmissionColor, _CozyColor;
        half _BumpScale, _Glossiness, _Metallic, _AOStrength, _Wetness, _NightOnly, _Macro;
        half _Detail, _Lift, _Sat, _Fill, _Rim;
        half _SidneyNight;       // global 0 = day, 1 = night (set by the day cycle)
        half _SidneyRain;        // global rain intensity now (ripples)
        half _SidneyWet;         // global lagged street wetness (SidWeather)
        half _SidneyPuddle;      // global puddle growth, lags the wetness
        float _SidneyFoliageClip;
        half _WetResponse, _Puddles;
        half _SidCoastalFilm, _SidCoastalDusk;
        half3 _SidCoastalHorizon;
        float4 _SidneyDryA[4];   // dry boxes (xz centre, xz half size) ...
        float4 _SidneyDryB[4];   // ... (cos yaw, sin yaw, bottom y, top y); unused slots have a negative size
        struct Input { float2 uv_MainTex; float4 color : COLOR; float3 worldPos; float3 viewDir; float3 worldNormal; float facing : VFACE; INTERNAL_DATA };

        half Luma(half3 c) { return dot(c, half3(0.299, 0.587, 0.114)); }

        float Hash12(float2 p) { float3 p3 = frac(p.xyx * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return frac((p3.x + p3.y) * p3.z); }
        float VNoise(float2 p)
        {
            float2 i = floor(p), f = frac(p), u = f * f * (3 - 2 * f);
            return lerp(lerp(Hash12(i), Hash12(i + float2(1, 0)), u.x), lerp(Hash12(i + float2(0, 1)), Hash12(i + 1), u.x), u.y);
        }
        // 1 out in the weather; 0 in the rooms below the town and inside the dry boxes
        half Outdoors(float3 wp)
        {
            half o = step(-20.0, wp.y);
            [unroll] for (int k = 0; k < 4; k++)
            {
                float4 a = _SidneyDryA[k], b = _SidneyDryB[k];
                float2 d = wp.xz - a.xy;
                float2 l = float2(d.x * b.x - d.y * b.y, d.x * b.y + d.y * b.x);
                if (abs(l.x) < a.z && abs(l.y) < a.w && wp.y > b.z && wp.y < b.w) o = 0;
            }
            return o;
        }
        // rain rings in a puddle: a slope (tangent xy) from two layers of hashed ~0.45 m cells, each dropping a ring about once a second
        float2 Ripples(float2 p, float t)
        {
            float2 g = 0;
            [unroll] for (int k = 0; k < 2; k++)
            {
                float2 q = p * 2.2 + k * float2(0.37, 0.71);
                float2 c = floor(q), f = frac(q);
                float h = Hash12(c + k * 19.7);
                float2 d = f - (float2(Hash12(c + 3.7), Hash12(c + 9.1)) * 0.5 + 0.25);
                float r = length(d);
                float ph = frac(t * 0.9 + h);
                float w = r - ph * 0.42;
                float ring = sin(w * 38) * saturate(1 - abs(w) * 16) * (1 - ph) * saturate(1 - r * 2.2);
                g += d / max(r, 1e-3) * ring;
            }
            return g;
        }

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
            #if !defined(UNITY_PASS_SHADOWCASTER)
            if (_SidneyFoliageClip > 0.5) clip(distance(IN.worldPos, _WorldSpaceCameraPos) - 0.35);
            #endif
            float2 uv = IN.uv_MainTex;
            half3 t = tex2D(_MainTex, uv).rgb;
            half3 avg = tex2Dlod(_MainTex, float4(uv, 0, 12)).rgb;          // whole-texture average
            half detail = Luma(clamp(t / max(avg, 0.03), 0.35, 1.8));
            half3 tint = IN.color.rgb;
            half painted = step(1.5, IN.color.a), ao = IN.color.a - 2 * painted;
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
            half3 alb = lerp(SidneyDye(Cozy(base)), tint, painted) * lerp(1, detail, _Detail);      // (a colour the player gave this piece: SidDye)
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, uv), _BumpScale * 0.35);
            o.Normal *= IN.facing >= 0 ? 1 : -1;
            half3 wn = WorldNormalVector(IN, o.Normal);
            // rain: lagged, outdoors only; lawns and leaves (low response) darken a touch but stay matte
            half rainWet = 0, puddle = 0;
            if (_SidneyWet + _SidneyPuddle > 0.001)          // uniform: dry days skip all of it
            {
                half outside = Outdoors(IN.worldPos);
                rainWet = saturate(_SidneyWet * saturate(wn.y) * _WetResponse * outside);
                half amount = _SidneyPuddle * _Puddles * outside;
                if (amount > 0.001)
                {
                    // small puddles in the lowest spots of level ground only: ~5 m blobs, a few per cent of the
                    // street at most, growing from their centres as the rain goes on
                    half level = smoothstep(0.965, 0.995, WorldNormalVector(IN, half3(0, 0, 1)).y) * step(0, IN.facing);   // never under a two-sided ground
                    float2 p = IN.worldPos.xz;
                    float n = VNoise(p * 0.19) * 0.62 + VNoise(p * 0.53 + 17.3) * 0.38;
                    float th = lerp(0.86, 0.72, saturate(amount));
                    puddle = smoothstep(th, th + 0.035, n) * level;
                }
            }
            half wet = max(saturate(_Wetness), rainWet);
            alb *= lerp(1, 0.75, wet);
            alb *= lerp(1, 0.7, puddle);                      // a thin dark film of water (the sky reflection does the rest)
            o.Albedo = alb;
            o.Smoothness = lerp(lerp(min(_Glossiness, 0.45), 0.8, max(saturate(_Wetness), rainWet * _WetResponse)), 0.96, puddle);
            if (puddle > 0.001)
            {
                // still water lies level; rings while it rains.  The rings are a world-space slope, taken into this
                // surface's tangent frame (street UVs run along x/z, the town's paths and plazas any which way)
                float2 rip = Ripples(IN.worldPos.xz, _Time.y) * 0.35 * saturate(_SidneyRain * 1.5);
                half3 water = normalize(half3(rip.x, 1, rip.y));
                half3 flat = half3(dot(WorldNormalVector(IN, half3(1, 0, 0)), water), dot(WorldNormalVector(IN, half3(0, 1, 0)), water), dot(WorldNormalVector(IN, half3(0, 0, 1)), water));
                o.Normal = normalize(lerp(o.Normal, flat, puddle));
            }
            o.Metallic = _Metallic * 0.5;
            o.Occlusion = lerp(1, ao, _AOStrength * 0.6);
            // soft fill so shadows stay colourful, and a warm rim that rounds the shapes
            half day = 1 - _SidneyNight;
            half ndv = saturate(dot(normalize(IN.viewDir), half3(0, 0, 1)));
            half rim = pow(1 - ndv, 3);
            half3 sky = ShadeSH9(half4(wn, 1));
            half3 fill = alb * sky * _Fill * (0.35 + 0.65 * day);
            half3 rimC = alb * half3(1.0, 0.86, 0.68) * rim * _Rim * (0.3 + 0.7 * day);
            o.Emission = fill + rimC + _EmissionColor.rgb * lerp(1, _SidneyNight, _NightOnly);
            // The existing weather mask limits the film to exposed pavement and dries it after rain.
            half film = _SidCoastalFilm * _Puddles * rainWet;
            o.Smoothness = lerp(o.Smoothness, .73, film);
            half3 reflectedSky = lerp(sky, _SidCoastalHorizon, _SidCoastalDusk * .8);
            o.Emission += reflectedSky * film * (.035 + .34 * rim) * (1 - _SidneyNight);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
