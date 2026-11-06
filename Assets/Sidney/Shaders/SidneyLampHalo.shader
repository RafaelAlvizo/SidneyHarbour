// Night lighting pass (Nov 2026): the soft glow round a street lamp's lantern seen from down the street.
// A camera-facing quad drawn additively at the lantern, fading in beyond ~12 m (close up the lantern's own bloom
// does this) and growing gently with distance so a lamp two blocks away still reads as a warm point of light:
// a street becomes a line of lamps all the way down.  _SidneyLampGlow (0..1) is set by SidneyDayCycle.UpdateLamps
// (0 by day, rising through dusk); fog fades the far ones into the night haze.  One material, GPU instanced.
Shader "Sidney/LampHalo"
{
    Properties
    {
        [HDR] _Color ("Tint", Color) = (1.0, 0.72, 0.45, 1)
        _Size ("Size at the lamp (m)", Float) = 1.1
        _Grow ("Growth per metre away", Float) = 0.009
        _Near ("Fade-in distance (m)", Float) = 12
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "IgnoreProjector"="True" "RenderType"="Transparent" "DisableBatching"="True" "PreviewType"="Plane" }
        Lighting Off Cull Off ZWrite Off ZTest LEqual
        Blend One One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half k : TEXCOORD1; UNITY_FOG_COORDS(2) };
            half4 _Color; float _Size, _Grow, _Near;
            half _SidneyLampGlow;

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 centre = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
                float3 toCam = _WorldSpaceCameraPos - centre;
                float dist = length(toCam);
                float size = _Size * (1 + dist * _Grow);
                float3 right = UNITY_MATRIX_V[0].xyz, up = UNITY_MATRIX_V[1].xyz;
                // a little towards the camera so the lantern's own glass doesn't cut the glow in half
                float3 wp = centre + toCam / max(dist, 0.001) * 0.35 + (right * v.vertex.x + up * v.vertex.y) * size;
                o.pos = mul(UNITY_MATRIX_VP, float4(wp, 1));
                o.uv = v.vertex.xy * 2;
                o.k = saturate((dist - _Near) / (_Near * 1.5)) * _SidneyLampGlow;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            half4 frag (v2f i) : SV_Target
            {
                half r = saturate(length(i.uv));
                half a = (1 - r); a = a * a * a;                    // soft, bright core
                half3 col = _Color.rgb * a * i.k;
                UNITY_APPLY_FOG_COLOR(i.fogCoord, col, half4(0, 0, 0, 0));
                return half4(col, 0);
            }
            ENDCG
        }
    }
    FallBack Off
}
