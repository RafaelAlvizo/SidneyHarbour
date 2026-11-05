// Restaurant & Bar mirror ball: the little squares of light it scatters over the walls and ceiling, drifting sideways as
// the ball turns.  Additive on a card laid against a wall (UV in metres via _Scale); each cell of a grid holds at most
// one soft spot (cells from UV1, in metres; the edge fade from UV0, 0..1) whose colour and brightness come from a hash of the cell, twinkling as it goes.  _Pulse is driven by
// SidRestaurantLights.
Shader "Sidney/DiscoSpots"
{
    Properties
    {
        [HDR] _Color ("Tint", Color) = (1, 0.9, 1, 1)
        _Scale ("Cells per metre (u, v)", Vector) = (3, 3, 0, 0)
        _Speed ("Drift (cells per second)", Float) = 0.35
        _Fill ("Share of cells lit", Range(0, 1)) = 0.35
        _Size ("Spot size", Range(0.05, 0.5)) = 0.18
        _Pulse ("Pulse", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+4" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Lighting Off Cull Off ZTest LEqual ZWrite Off
        Blend One One
        Offset -1, -1
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv1 : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 m : TEXCOORD1; };
            half4 _Color; float4 _Scale; float _Speed, _Fill, _Size, _Pulse;
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.m = v.uv1; return o; }
            float Hash(float2 c) { return frac(sin(dot(c, float2(127.1, 311.7))) * 43758.5453); }
            half4 frag (v2f i) : SV_Target
            {
                float2 g = i.m * _Scale.xy + float2(_Time.y * _Speed, 0);
                float2 cell = floor(g), f = frac(g) - 0.5;
                float h = Hash(cell), h2 = Hash(cell + 17.3), h3 = Hash(cell + 41.7);
                if (h > _Fill) return 0;
                float2 off = (float2(h2, h3) - 0.5) * 0.5;
                float2 q = abs(f - off);
                float spot = 1 - smoothstep(_Size * 0.55, _Size, max(q.x, q.y * 1.15));
                float twinkle = 0.55 + 0.45 * sin(_Time.y * (2.0 + h2 * 4.0) + h3 * 6.2832);
                half3 tint = lerp(half3(1, 0.55, 0.9), half3(0.55, 0.75, 1), h2);
                tint = lerp(tint, half3(1, 0.95, 0.85), step(0.7, h3));
                // fade out near the card's edges so it never shows a hard border on the wall
                float edge = smoothstep(0, 0.08, i.uv.x) * smoothstep(0, 0.08, 1 - i.uv.x) * smoothstep(0, 0.1, i.uv.y) * smoothstep(0, 0.1, 1 - i.uv.y);
                return half4(_Color.rgb * tint * spot * twinkle * edge * _Pulse, 0);
            }
            ENDCG
        }
    }
    FallBack Off
}
