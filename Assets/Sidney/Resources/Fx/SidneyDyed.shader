// A department store piece in a colour of the player's own (SidDye): Unity's Standard look (their materials are plain Standard,
// one picture and a gloss) with the piece's own colours replaced.
Shader "Sidney/Dyed"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0,1)) = 0.12
        _Metallic ("Metallic", Range(0,1)) = 0
        [HideInInspector] _DyeFrom1 ("Own colour", Vector) = (0,0,0,0)
        [HideInInspector] _DyeTo1 ("Given colour", Vector) = (0,0,0,0)
        [HideInInspector] _DyeFrom2 ("Own second colour", Vector) = (0,0,0,0)
        [HideInInspector] _DyeTo2 ("Given second colour", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        #pragma multi_compile_instancing
        #include "../../Shaders/SidneyDye.cginc"
        sampler2D _MainTex; fixed4 _Color; half _Glossiness, _Metallic;
        struct Input { float2 uv_MainTex; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            o.Albedo = SidneyDye(tex2D(_MainTex, IN.uv_MainTex).rgb * _Color.rgb);
            o.Smoothness = _Glossiness; o.Metallic = _Metallic; o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
