// Housing plots (SidHousing, Update 2.0).  _Mode 0: the soft green surface draped over a plot's lawn,
// with a glowing border that breathes and a slow shimmer running round the edge.  The mesh carries
// uv.x = metres inside the plot edge (negative in the soft outer skirt), uv2 = position / half-size
// (the angle round the border is taken per pixel, so the shimmer has no seam) and vertex alpha = 0 at
// the mesh rim, so nothing ever ends in a hard line.  _Mode 1: the see-through
// preview of a house before you build it (fresnel glow, gentle rising lines); drawn after a depth-only
// copy of the same model (_ColorMask 0, _ZWrite 1) so only the front-most surface shows.
// Built-in RP, alpha blended, no shadows, fog aware.
Shader "Sidney/PlotHighlight"
{
    Properties
    {
        _Color ("Fill", Color) = (0.30, 0.92, 0.70, 0.30)
        _EdgeColor ("Edge glow", Color) = (0.86, 1.0, 0.93, 1.0)
        _EdgeWidth ("Edge band (m)", Float) = 0.35
        _Fade ("Fade", Range(0, 1)) = 1
        _Mode ("Mode (0 plot, 1 ghost)", Float) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
        [Enum(Off, 0, On, 1)] _ZWrite ("ZWrite", Float) = 0
        _ColorMask ("Color mask", Float) = 15
        _OffsetFactor ("Offset factor", Float) = -1
        _OffsetUnits ("Offset units", Float) = -1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "ForceNoShadowCasting"="True" "PreviewType"="Plane" }
        Pass
        {
            Lighting Off
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite [_ZWrite]
            ZTest LEqual
            Cull [_Cull]
            ColorMask [_ColorMask]
            Offset [_OffsetFactor], [_OffsetUnits]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct v2f
            {
                float4 pos : SV_POSITION; float4 color : COLOR; float4 uv : TEXCOORD0;
                float3 wpos : TEXCOORD1; float3 wn : TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };
            fixed4 _Color, _EdgeColor; float _EdgeWidth, _Fade, _Mode;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color; o.uv = float4(v.uv, v.uv2);
                o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.wn = UnityObjectToWorldNormal(v.normal);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float t = _Time.y;
                fixed4 c;
                if (_Mode < 0.5)
                {
                    float d = i.uv.x;
                    float breathe = 0.8 + 0.2 * sin(t * 2.1);
                    // a crisp bright line right on the edge, a soft glow fading inwards, a faint halo outside
                    float rim = smoothstep(0.12, 0.03, abs(d - 0.05));
                    float inner = d > 0 ? exp(-d / max(_EdgeWidth, 0.01)) : 0;
                    float halo = d < 0 ? exp(d / 0.16) : 0;
                    // a few soft highlights travelling slowly round the border (five whole cycles per turn: the
                    // angle's jump from +pi to -pi lands on the same phase, so there is no seam)
                    float around = atan2(i.uv.w, i.uv.z + 1e-5) * 0.15915494;      // (never atan2(0, 0))
                    float run = pow(saturate(sin((around * 5.0 - t * 0.12) * 6.2831853) * 0.5 + 0.5), 8);
                    float edge = saturate(rim * (0.75 + 0.25 * run) + inner * 0.55 * breathe + halo * 0.45 * breathe);
                    float fill = d > 0 ? _Color.a * (0.85 + 0.15 * breathe) : 0;
                    c.rgb = lerp(_Color.rgb, _EdgeColor.rgb, saturate(edge * 1.2 + run * rim * 0.3));
                    c.a = saturate(fill + edge * _EdgeColor.a) * i.color.a * _Fade;
                }
                else
                {
                    float3 n = normalize(i.wn);
                    float3 v = normalize(_WorldSpaceCameraPos - i.wpos);
                    float fres = pow(1 - saturate(abs(dot(n, v))), 2.5);
                    float lum = dot(i.color.rgb, float3(0.3, 0.59, 0.11));          // keeps windows, timbers and roof readable
                    float top = 0.7 + 0.3 * saturate(n.y * 0.5 + 0.5);
                    float scan = smoothstep(0.9, 1.0, frac(i.wpos.y * 1.4 - t * 0.45)) * 0.22;
                    c.rgb = lerp(_Color.rgb * (0.7 + 0.3 * lum) * top, _EdgeColor.rgb, saturate(fres * 0.85 + scan));
                    c.a = saturate(_Color.a + fres * 0.45 + scan * 0.35) * _Fade;
                }
                UNITY_APPLY_FOG(i.fogCoord, c);
                return c;
            }
            ENDCG
        }
    }
}
