// Character skin: painted albedo, soft subsurface-style wrap and rim scatter.
Shader "Sidney/Skin"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Smooth ("Smoothness", Range(0,1)) = 0.38
        _Scatter ("Scatter colour", Color) = (0.85, 0.32, 0.22, 1)
        _ScatterAmt ("Scatter amount", Range(0,1)) = 0.22
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.5
        sampler2D _MainTex; fixed4 _Color, _Scatter; half _Smooth, _ScatterAmt;
        struct Input { float2 uv_MainTex; float3 viewDir; float3 worldNormal; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Albedo = c.rgb;
            half ndv = saturate(dot(normalize(IN.viewDir), normalize(IN.worldNormal)));
            half rim = pow(1 - ndv, 3);
            // light bleeding through thin skin (ears, nose) and the soft rim of real skin
            half3 amb = ShadeSH9(half4(normalize(IN.worldNormal), 1));
            o.Emission = c.rgb * _Scatter.rgb * _ScatterAmt * (0.35 + rim) * (amb + 0.25);
            o.Smoothness = _Smooth * (0.85 + 0.15 * rim);
            o.Metallic = 0;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
