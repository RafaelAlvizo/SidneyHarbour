// Update 2.0 rain drops and splash rings (Built-in particles, alpha blended, no texture).
// The streak is drawn procedurally with a soft falloff that is the same along both quad axes, so
// it reads right whichever way the stretched billboard lays its UVs.  Drops fade out near the lens
// (no giant bars), take their colour from the scene light (_SidneyRainTint, set by SidWeather, so
// they dim at night instead of glowing) and fade into the fog with distance.  Drops are hidden under
// the sea surface (the water has no collider to stop them), in the rooms below the town and inside
// the dry boxes (the walk-in cottage; while you're inside it its column reaches up to the sky, so no
// rain falls into the open dollhouse while it keeps falling all round it).
Shader "Sidney/Rain"
{
    Properties
    {
        _Ring ("Splash ring (0 = streak)", Float) = 0
        _Opacity ("Opacity", Range(0, 2)) = 1
        _NearFade ("Near fade start, end (m)", Vector) = (0.5, 2.2, 0, 0)
        _Lift ("Lift above the surface (m)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            half _Ring, _Opacity, _Lift;
            float4 _NearFade;
            half4 _SidneyRainTint;      // global: rgb = light on the drops, a = overall opacity
            float _SidneySeaY;          // global: sea surface height
            float4 _SidneyDryA[4];      // dry boxes: xz centre, xz half size
            float4 _SidneyDryB[4];      // cos yaw, sin yaw, bottom y, top y (Sidney/Lit's wet mask)
            float4 _SidneyDryC[4];      // x = top y for the rain (higher while the player is inside)

            half Sheltered(float3 wp)
            {
                half hide = wp.y < -20 || (_SidneySeaY != 0 && wp.y < _SidneySeaY - 0.05) ? 1 : 0;
                [unroll] for (int k = 0; k < 4; k++)
                {
                    float4 a = _SidneyDryA[k], b = _SidneyDryB[k];
                    float2 d = wp.xz - a.xy;
                    float2 l = float2(d.x * b.x - d.y * b.y, d.x * b.y + d.y * b.x);
                    if (abs(l.x) < a.z && abs(l.y) < a.w && wp.y > b.z && wp.y < max(b.w, _SidneyDryC[k].x)) hide = 1;
                }
                return hide;
            }
            struct appdata { float4 vertex : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; UNITY_FOG_COORDS(1) };

            v2f vert (appdata v)
            {
                v2f o;
                float4 wp = mul(unity_ObjectToWorld, v.vertex);
                half dry = Sheltered(wp.xyz);
                // splash rings sit on the surface they hit: lift them a little (along world up, so from
                // below an awning they stay hidden behind it) to keep them from z-fighting
                wp.y += _Lift;
                float3 vp = mul(UNITY_MATRIX_V, wp).xyz;
                o.pos = mul(UNITY_MATRIX_P, float4(vp, 1));
                half near = saturate((-vp.z - _NearFade.x) / max(_NearFade.y - _NearFade.x, 0.01));
                half4 tint = _SidneyRainTint.a > 0 ? _SidneyRainTint : half4(0.8, 0.85, 0.95, 1);
                o.color = half4(v.color.rgb * tint.rgb, v.color.a * near * _Opacity * tint.a * (1 - dry));
                o.uv = v.uv;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                float2 d = i.uv * 2 - 1;
                half a;
                if (_Ring > 0.5)
                {
                    half r = length(d);
                    a = saturate(1 - abs(r - 0.7) * 5) * saturate((1 - r) * 8);
                }
                else
                {
                    a = saturate(1 - d.x * d.x) * saturate(1 - d.y * d.y);
                    a *= a;
                }
                half4 c = half4(i.color.rgb, i.color.a * a);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
