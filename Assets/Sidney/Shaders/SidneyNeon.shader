// Harbor Arcade light sources: neon tubes, cabinet attract screens, marquees and lit sign faces.
// Unlit, HDR: _Color * _Boost above the bloom threshold (1.25) makes the piece glow through the camera's bloom.
// _Scan adds CRT scanlines across the texture's own rows (cabinet screens; _MainTex_ST picks the animation frame).
// _Day dims a street-facing sign by day (the town's _SidneyNight global is 1 at night).
// _Pulse is driven per renderer by SidArcadeLights (a soft flicker / breathing); 1 when nothing drives it.
Shader "Sidney/Neon"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        [HDR] _Color ("Tint", Color) = (1,1,1,1)
        _Boost ("Brightness", Range(0, 8)) = 2.2
        _Scan ("Scanlines", Range(0, 1)) = 0
        _ScanRows ("Scanline rows (per texture)", Float) = 160
        _Pulse ("Pulse", Range(0, 2)) = 1
        _Day ("Brightness by day (x night)", Range(0, 1)) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Visible faces", Float) = 2
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Cull [_Cull]
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 raw : TEXCOORD1; UNITY_FOG_COORDS(2) };
            sampler2D _MainTex; float4 _MainTex_ST; half4 _Color; half _Boost, _Scan, _ScanRows, _Pulse, _Day; half _SidneyNight;
            v2f vert (appdata v)
            {
                v2f o; UNITY_SETUP_INSTANCE_ID(v);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex); o.raw = v.uv;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                half3 c = tex2D(_MainTex, i.uv).rgb * _Color.rgb * _Boost * _Pulse * lerp(_Day, 1, saturate(_SidneyNight));
                half scan = 1 - _Scan * (0.5 + 0.5 * cos(i.raw.y * _ScanRows * 6.2832));
                c *= scan;
                half4 o = half4(c, 1);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, o, unity_FogColor * 0.3);
                return o;
            }
            ENDCG
        }
    }
    FallBack Off
}
