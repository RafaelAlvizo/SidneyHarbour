Shader "Sidney/Meshy Paint"
{
    Properties
    {
        _MainTex ("Original base colour", 2D) = "white" {}
        _BumpMap ("Original normals", 2D) = "bump" {}
        _MetallicGlossMap ("Metallic / smoothness", 2D) = "white" {}
        _Paint ("Panel colour multiplier", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        #pragma multi_compile_instancing
        sampler2D _MainTex, _BumpMap, _MetallicGlossMap;
        fixed4 _Paint;
        struct Input { float2 uv_MainTex; float4 color : COLOR; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 base = tex2D(_MainTex, IN.uv_MainTex);
            o.Albedo = base.rgb * lerp(fixed3(1,1,1), _Paint.rgb, IN.color.r);
            o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));
            fixed4 packed = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            o.Metallic = packed.r;
            o.Smoothness = packed.a;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
