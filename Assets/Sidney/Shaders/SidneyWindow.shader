// Window glass with a parallax "interior mapping" room behind it.
// UVs span 0..1 across each pane.  The room's back wall comes from an atlas
// (4 x 2 rooms); side walls, floor and ceiling are shaded procedurally.
Shader "Sidney/Window"
{
    Properties
    {
        _RoomAtlas ("Room back walls (4x2)", 2D) = "gray" {}
        _ShopAtlas ("Shop back walls (4x2)", 2D) = "gray" {}
        _Depth ("Room depth", Range(0.2, 3)) = 1.2
        _Glass ("Glass tint", Color) = (0.55,0.65,0.68,1)
        _Smooth ("Smoothness", Range(0,1)) = 0.93
        _Shop ("Shop window (always lit)", Float) = 0
        _LitChance ("Chance a room is lit at night", Range(0,1)) = 0.7
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.5
        sampler2D _RoomAtlas, _ShopAtlas;
        half _Depth, _Smooth, _Shop, _LitChance;
        fixed4 _Glass;
        half _SidneyNight;
        struct Input { float2 uv_RoomAtlas; float3 viewDir; float3 worldPos; };

        float hash13(float3 p) { p = frac(p * 0.1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = saturate(IN.uv_RoomAtlas);
            // Enterable shops use separate clear panes with actual, trade-specific displays.
            // Background storefronts have softly frosted glass: random atlas rooms used to
            // show books, groceries and impossible perspective through every door and transom.
            if (_Shop > 0.5)
            {
                half night = saturate(_SidneyNight);
                half vertical = smoothstep(0.0, 1.0, uv.y);
                half3 tint = lerp(half3(0.25, 0.40, 0.43), half3(0.48, 0.61, 0.61), vertical);
                o.Albedo = tint * 0.58;
                o.Emission = lerp(tint * 0.13, half3(0.34, 0.27, 0.17) * (0.7 + vertical * 0.3), night);
                o.Smoothness = 0.42;
                o.Metallic = 0;
                o.Occlusion = 1;
                o.Normal = float3(0, 0, 1);
                o.Alpha = 1;
                return;
            }
            float3 v = normalize(IN.viewDir);             // tangent space, surface -> eye
            float3 dir = float3(-v.x, -v.y, -v.z / _Depth);
            float3 pos = float3(uv * 2 - 1, 1);
            float3 id = 1.0 / (dir + 1e-5);
            float3 k = abs(id) - pos * id;
            float t = min(min(k.x, k.y), k.z);
            float3 h = pos + t * dir;                      // hit point in room space [-1,1]^3

            float3 cell = _Shop > 0.5 ? floor(IN.worldPos / float3(9.0, 6.0, 9.0)) : floor(IN.worldPos / float3(2.6, 3.1, 2.6));
            float r = hash13(cell);
            float r2 = hash13(cell + 17.3);
            float idx = floor(r * 8);
            float2 atlasUV = float2((fmod(idx, 4) + (h.x * 0.5 + 0.5)) / 4, (floor(idx / 4) + (h.y * 0.5 + 0.5)) / 2);

            half3 wallCol = lerp(half3(0.80, 0.74, 0.62), half3(0.62, 0.70, 0.66), r2);
            half3 col;
            half depthShade = saturate(0.55 + 0.45 * (h.z * 0.5 + 0.5));
            half3 backCol = _Shop > 0.5 ? tex2D(_ShopAtlas, atlasUV).rgb : tex2D(_RoomAtlas, atlasUV).rgb;
            if (t == k.z)        col = backCol;
            else if (t == k.x)   col = wallCol * (0.72 + 0.1 * sign(h.x));
            else if (h.y < 0)    col = (_Shop > 0.5 ? half3(0.62, 0.52, 0.40) : half3(0.42, 0.30, 0.20)) * (0.8 + 0.2 * frac(h.z * 4));   // wooden floor
            else                 col = half3(0.92, 0.90, 0.85);                                   // ceiling
            col *= depthShade;

            // shops: a display table / counter part-way into the room for parallax depth
            if (_Shop > 0.5)
            {
                float tc = (0.35 - pos.z) / dir.z;          // plane at room depth z = 0.35
                float3 hc = pos + tc * dir;
                if (tc > 0 && tc < t && hc.y < -0.42 && abs(hc.x) < 0.7)
                {
                    half3 table = lerp(half3(0.55, 0.40, 0.28), half3(0.86, 0.84, 0.80), step(0.5, r2));
                    // goods on the table top edge
                    half goods = step(-0.52, hc.y) * step(0.5, frac(hc.x * 6 + r * 3));
                    half3 gcol = lerp(half3(0.75, 0.32, 0.30), half3(0.30, 0.48, 0.62), frac(floor(hc.x * 6) * 0.37 + r));
                    col = lerp(table * 0.85, gcol, goods);
                }
            }

            // Curtains / blinds on some residential windows.
            half curtain = (_Shop < 0.5 && r2 > 0.55) ? smoothstep(0.62, 0.7, abs(uv.x * 2 - 1) + 0.15 * sin(uv.y * 40)) : 0;
            half blind = (_Shop < 0.5 && r2 < 0.18) ? step(uv.y, 1 - r2 * 3) * (0.85 + 0.15 * sin(uv.y * 160)) : 0;
            half3 curtainCol = lerp(half3(0.85, 0.80, 0.70), half3(0.55, 0.30, 0.28), frac(r * 7));
            col = lerp(col, curtainCol, saturate(curtain));
            col = lerp(col, half3(0.9, 0.88, 0.82), saturate(blind));

            half lit = (_Shop > 0.5 || r < _LitChance) ? 1 : 0;
            half day = 1 - _SidneyNight;
            half3 interior = col * (day * (_Shop > 0.5 ? 0.75 : 0.45) + _SidneyNight * lit * (_Shop > 0.5 ? 1.7 : 1.45) * half3(1.0, 0.82, 0.58) + _SidneyNight * (1 - lit) * 0.03);
            interior *= (_Shop > 0.5) ? 1.15 : 1.0;

            // storybook glass: two soft diagonal highlight streaks
            half streak = smoothstep(0.06, 0.0, abs(frac(uv.x * 0.9 + uv.y * 0.9) - 0.32)) * 0.8 + smoothstep(0.025, 0.0, abs(frac(uv.x * 0.9 + uv.y * 0.9) - 0.45)) * 0.6;
            o.Albedo = _Glass.rgb * 0.12;
            interior += half3(0.85, 0.95, 1.0) * streak * 0.35 * day;
            half3 glassTint = lerp(_Glass.rgb, half3(0.9, 0.94, 0.95), _Shop);
            o.Emission = interior * glassTint * 1.5;
            o.Occlusion = lerp(0.6, 0.3, _Shop);    // shop glass: keep sky reflections from washing out the display
            o.Smoothness = _Smooth * 0.8;
            o.Metallic = 0.05;
            o.Normal = float3(0, 0, 1);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
