Shader "Sidney/Eye"
{
    Properties { _MainTex ("Eye", 2D) = "white" {} _Smooth ("Wetness", Range(0,1)) = 0.9 }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard
        #pragma target 3.0
        sampler2D _MainTex; half _Smooth;
        struct Input { float2 uv_MainTex; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex);
            o.Albedo = c.rgb * 0.92; o.Smoothness = _Smooth; o.Emission = c.rgb * 0.06; o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
