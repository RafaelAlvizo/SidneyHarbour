// Worn road paint: alpha-tested, sits a few millimetres above the asphalt.
Shader "Sidney/Decal"
{
    Properties { _Color ("Colour", Color) = (0.95,0.95,0.92,1) _MainTex ("Wear (A)", 2D) = "white" {} _Cutoff ("Cutoff", Range(0,1)) = 0.35 }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Offset -1, -1
        CGPROGRAM
        #pragma surface surf Standard alphatest:_Cutoff
        #pragma target 3.0
        sampler2D _MainTex; fixed4 _Color;
        struct Input { float2 uv_MainTex; float4 color : COLOR; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex);
            half3 tint = IN.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            tint = GammaToLinearSpace(tint);
            #endif
            o.Albedo = c.rgb * _Color.rgb * tint; o.Smoothness = 0.35; o.Alpha = c.a;
        }
        ENDCG
    }
}
