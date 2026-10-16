// Fabric: tiling weave/knit detail (R), two-colour pattern mask (G) and fuzz/sheen (B).
Shader "Sidney/Cloth"
{
    Properties
    {
        _MainTex ("Fabric (R detail, G pattern, B sheen)", 2D) = "gray" {}
        _Color ("Colour", Color) = (0.6, 0.6, 0.6, 1)
        _Color2 ("Pattern colour", Color) = (0.9, 0.9, 0.9, 1)
        _Smooth ("Smoothness", Range(0,1)) = 0.12
        _Sheen ("Sheen", Range(0,2)) = 0.6
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.5
        sampler2D _MainTex; fixed4 _Color, _Color2; half _Smooth, _Sheen;
        struct Input { float2 uv_MainTex; float3 viewDir; float facing : VFACE; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 t = tex2D(_MainTex, IN.uv_MainTex);
            half3 base = lerp(_Color.rgb, _Color2.rgb, t.g);
            o.Albedo = base * (0.55 + t.r * 0.9);
            o.Normal = float3(0, 0, IN.facing > 0 ? 1 : -1);
            half ndv = saturate(abs(dot(normalize(IN.viewDir), o.Normal)));
            half rim = pow(1 - ndv, 4);
            o.Emission = o.Albedo * rim * t.b * _Sheen * 0.35;
            o.Occlusion = IN.facing > 0 ? 1 : 0.4;     // inside of garments stays dim
            o.Smoothness = _Smooth;
            o.Metallic = 0;
        }
        ENDCG
    }
    FallBack "Standard"
}
