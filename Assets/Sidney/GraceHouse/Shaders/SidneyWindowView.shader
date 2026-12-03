// Grace's House (ticket 14J): the view through a window of a room below the town.  Each window has its own view of the town,
// rendered from where that window really is (SidneyGraceHouseViews.cs): by day, at golden hour and at night, blended by the time
// of day (globals _SidViewDusk, _SidViewNight set by SidGraceHouse), and a mask (R = open water, G = sky).  Very subtle life:
// the water ripples and glints, soft light drifts across the sky, and now and then a bird or two crosses it.
Shader "Sidney/WindowView"
{
    Properties
    {
        _DayTex ("Day", 2D) = "white" {}
        _DuskTex ("Golden hour", 2D) = "white" {}
        _NightTex ("Night", 2D) = "black" {}
        _MaskTex ("Mask (R water, G sky)", 2D) = "black" {}
        _Seed ("Seed", Float) = 0
        _Bright ("Brightness", Float) = 1
        _Frost ("Frosted glass", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Cull Back
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _DayTex, _DuskTex, _NightTex, _MaskTex;
            float _Seed, _Bright, _Frost;
            float _SidViewDusk, _SidViewNight;
            // the see-through windows: the town as seen from where you stand in the house above (SidGraceHouse's window camera)
            sampler2D _SidPortalTex;
            float _SidPortalOn;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 scr : TEXCOORD1; };

            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.scr = ComputeScreenPos(o.pos); return o; }

            // distance from p to the segment a-b
            float Seg(float2 p, float2 a, float2 b) { float2 pa = p - a, ba = b - a; float h = saturate(dot(pa, ba) / dot(ba, ba)); return length(pa - ba * h); }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 uv = i.uv;
                float t = _Time.y;
                if (_SidPortalOn > 0.5)
                {
                    // the real view through the glass, with the faintest sheen of the pane
                    float2 su = i.scr.xy / i.scr.w;
                    float3 v = tex2D(_SidPortalTex, su).rgb;
                    if (_Frost > 0.5)
                    {
                        // frosted bathroom glass: a soft blur of the view, milky
                        float3 acc = 0;
                        for (int a = -2; a <= 2; a++) for (int b = -2; b <= 2; b++) acc += tex2D(_SidPortalTex, su + float2(a, b) * 0.012).rgb;
                        v = lerp(acc / 25.0, float3(0.93, 0.95, 0.96), 0.55);
                    }
                    float sheen = saturate(1.0 - abs(uv.y - 0.78 + uv.x * 0.25) * 9.0) * 0.05;
                    return fixed4(v * 0.97 + sheen, 1);
                }
                float4 m = tex2D(_MaskTex, uv);
                float water = m.r, sky = m.g;
                float night = saturate(_SidViewNight), dusk = saturate(_SidViewDusk);
                // the water moves a little: a slow ripple of the picture where there is open water
                float2 d = float2(sin(uv.y * 160.0 + t * 1.2 + _Seed) * 0.0011, cos(uv.x * 70.0 + t * 0.9 + _Seed) * 0.0007) * water;
                float2 uw = uv + d;
                float3 c = lerp(lerp(tex2D(_DayTex, uw).rgb, tex2D(_DuskTex, uw).rgb, dusk), tex2D(_NightTex, uw).rgb, night);
                if (_Frost > 0.5) c = lerp(c, float3(0.93, 0.95, 0.96), 0.6);
                // glints on the water by day (warm at golden hour), a faint shimmer of the moon at night
                float g = pow(saturate(sin(uv.x * 380.0 + t * 1.6 + sin(uv.y * 210.0 - t * 1.3) * 3.0 + _Seed)), 48.0);
                c += water * g * lerp(lerp(float3(0.30, 0.30, 0.28), float3(0.45, 0.32, 0.16), dusk), float3(0.10, 0.11, 0.14), night);
                // soft light drifting across the sky (thin passing cloud)
                float n = (sin(uv.x * 5.0 + t * 0.025 + _Seed) * 0.5 + 0.5) * (sin(uv.y * 7.0 - t * 0.018 + _Seed * 2.0) * 0.5 + 0.5);
                c += sky * n * 0.05 * (1.0 - night);
                // a bird or two, now and then, gliding across the sky with a slow wing beat (by day only)
                float birds = 0;
                for (int k = 0; k < 2; k++)
                {
                    float period = 46.0 + k * 13.0;
                    float ph = frac((t + _Seed * 7.3 + k * 21.0) / period);
                    float2 at = float2(lerp(-0.15, 1.15, ph), 0.74 + 0.1 * sin(_Seed + k * 2.1) + 0.015 * sin(t * 0.7 + k));
                    float2 p = (uv - at) * float2(1.0, 1.6);
                    float flap = 0.006 * sin(t * 5.0 + k * 1.7);
                    float s = 0.012;
                    float dv = min(Seg(p, float2(-s, s * 0.45 + flap), float2(0, 0)), Seg(p, float2(0, 0), float2(s, s * 0.45 + flap)));
                    birds = max(birds, 1.0 - smoothstep(0.0012, 0.0025, dv));
                }
                c = lerp(c, float3(0.22, 0.22, 0.25), birds * sky * (1.0 - night) * 0.85);
                return fixed4(c * _Bright, 1);
            }
            ENDCG
        }
    }
    FallBack "Unlit/Texture"
}
