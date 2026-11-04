// Harbor Arcade glow cards: a soft additive halo behind neon tubes and over screens (the light a real neon tube
// throws on the wall behind it).  Texture alpha shapes it; _Color (HDR) tints; _Pulse is driven by SidArcadeLights.
Shader "Sidney/Glow"
{
    Properties
    {
        _MainTex ("Halo", 2D) = "white" {}
        [HDR] _Color ("Tint", Color) = (1,0.4,0.9,1)
        _Pulse ("Pulse", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Lighting Off Cull Off ZTest LEqual ZWrite Off
        Blend One One
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            sampler2D _MainTex; half4 _Color; half _Pulse;
            v2f vert (appdata v) { v2f o; UNITY_SETUP_INSTANCE_ID(v); o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; return o; }
            half4 frag (v2f i) : SV_Target { half a = tex2D(_MainTex, i.uv).a; return half4(_Color.rgb * a * _Pulse, 0); }
            ENDCG
        }
    }
    FallBack Off
}
