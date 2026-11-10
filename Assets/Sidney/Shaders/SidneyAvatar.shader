// The customisable player bodies (Tools/prepare_character_closet.py).  Each body is one painted Meshy
// texture; a mask made with it marks the skin (R) and the irises (G), so the character creator can change
// skin and eye colour without touching the clothes.  Skin keeps the texture's own light, blush and shade
// (it is scaled from the body's measured skin colour to the chosen one); irises keep their own pattern
// (the chosen colour, as bright as the original was at that texel).
Shader "Sidney/Avatar"
{
    Properties
    {
        _MainTex ("Painted colour", 2D) = "white" {}
        _BumpMap ("Normals", 2D) = "bump" {}
        _MaskTex ("Mask: R skin, G iris", 2D) = "black" {}
        _SkinColor ("Chosen skin colour (A = strength)", Color) = (1,1,1,0)
        _SkinRef ("Skin colour of the texture", Color) = (1,0.65,0.48,1)
        _EyeColor ("Chosen eye colour (A = strength)", Color) = (1,1,1,0)
        _EyeRef ("Iris colour of the texture", Color) = (0.3,0.2,0.1,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.22
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex, _BumpMap, _MaskTex;
        fixed4 _SkinColor, _SkinRef, _EyeColor, _EyeRef;
        half _Glossiness;
        struct Input { float2 uv_MainTex; };

        half3 ToGamma (half3 c)
        {
            #ifndef UNITY_COLORSPACE_GAMMA
            c = LinearToGammaSpace(c);       // the references were measured on the sRGB texture
            #endif
            return c;
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            half3 c = ToGamma(tex2D(_MainTex, IN.uv_MainTex).rgb);
            fixed4 mask = tex2D(_MaskTex, IN.uv_MainTex);
            half3 skin = c * ToGamma(_SkinColor.rgb) / max(ToGamma(_SkinRef.rgb), 0.08);
            c = lerp(c, saturate(skin), mask.r * _SkinColor.a);
            half luma = dot(c, half3(0.299, 0.587, 0.114));
            half refLuma = max(dot(ToGamma(_EyeRef.rgb), half3(0.299, 0.587, 0.114)), 0.06);
            half3 eye = ToGamma(_EyeColor.rgb) * clamp(luma / refLuma, 0.0, 2.4);
            c = lerp(c, saturate(eye), mask.g * _EyeColor.a);
            #ifndef UNITY_COLORSPACE_GAMMA
            c = GammaToLinearSpace(c);
            #endif
            o.Albedo = c;
            o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));
            o.Metallic = 0;
            o.Smoothness = _Glossiness;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
