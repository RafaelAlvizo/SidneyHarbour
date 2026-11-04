// Restaurant & Bar dance floor: the coloured light the stage rig and the mirror ball throw on the floor.
// Additive over the parquet, animated entirely here (no script): a slowly turning sunburst of beams whose colours drift
// between three tints, soft travelling rings, and a few moving spot pools, inside a rounded rectangle (UV 0..1 across
// the floor quad; _Aspect = width / depth).  _Pulse is driven per renderer by SidRestaurantLights (the beat).
Shader "Sidney/DanceFloor"
{
    Properties
    {
        [HDR] _ColorA ("Tint A", Color) = (1.0, 0.35, 0.8, 1)
        [HDR] _ColorB ("Tint B", Color) = (0.55, 0.35, 1.0, 1)
        [HDR] _ColorC ("Tint C", Color) = (0.3, 0.75, 1.0, 1)
        _Beams ("Beams", Float) = 12
        _Speed ("Turn speed", Float) = 0.05
        _Aspect ("Width / depth", Float) = 1.4
        _Corner ("Corner radius (uv)", Float) = 0.12
        _Strength ("Strength", Range(0, 3)) = 1
        _Pulse ("Pulse", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Lighting Off Cull Back ZTest LEqual ZWrite Off
        Blend One One
        Offset -1, -1
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_FOG_COORDS(1) };
            half4 _ColorA, _ColorB, _ColorC; float _Beams, _Speed, _Aspect, _Corner, _Strength, _Pulse;
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; UNITY_TRANSFER_FOG(o, o.pos); return o; }
            float RoundBox(float2 p, float2 b, float r) { float2 q = abs(p) - b + r; return length(max(q, 0)) + min(max(q.x, q.y), 0) - r; }
            half4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                float2 p = (i.uv - 0.5) * float2(_Aspect, 1);
                float r = length(p), a = atan2(p.y, p.x);
                // the sunburst: beams turning slowly, every other one a different tint
                float b = cos(a * _Beams + t * _Speed * 6.2832);
                float beam = pow(saturate(b), 2.5);
                float tw = 0.5 + 0.5 * sin(t * 0.45 + a * 2.0);
                half3 col = lerp(_ColorA.rgb, _ColorB.rgb, tw);
                col = lerp(col, _ColorC.rgb, saturate(0.5 + 0.5 * sin(t * 0.3 - r * 4.0)) * 0.6);
                float glow = (0.18 + 0.82 * beam) * (1 - smoothstep(0.05, 0.62 * _Aspect, r));
                // soft rings travelling outwards and a bright heart in the middle
                glow += 0.16 * pow(0.5 + 0.5 * sin(r * 22 - t * 2.2), 6) * (1 - smoothstep(0.1, 0.7, r));
                glow += 0.45 * (1 - smoothstep(0.0, 0.16, r));
                // two spot pools wandering over the floor
                float2 s1 = float2(sin(t * 0.37) * 0.42 * _Aspect, cos(t * 0.29) * 0.3);
                float2 s2 = float2(sin(t * 0.23 + 2.1) * 0.4 * _Aspect, sin(t * 0.41 + 1.3) * 0.32);
                half3 spots = _ColorC.rgb * (1 - smoothstep(0.05, 0.16, length(p - s1))) + _ColorA.rgb * (1 - smoothstep(0.05, 0.15, length(p - s2)));
                // inside the rounded rectangle only, fading a little before its edge
                float d = RoundBox(p, float2(0.5 * _Aspect, 0.5), _Corner);
                float m = 1 - smoothstep(-0.06, 0.0, d);
                half3 c = (col * glow + spots * 0.9) * m * _Strength * _Pulse;
                half4 o = half4(c, 0);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, o, half4(0, 0, 0, 0));
                return o;
            }
            ENDCG
        }
    }
    FallBack Off
}
