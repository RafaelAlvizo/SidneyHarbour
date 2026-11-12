// The playable characters (Tools/prepare_character.py).  Each character is one painted texture; a mask made with
// it marks the skin (R), the irises (G), the hair with the brows (B) and the beard (1 - A: a mask without alpha has
// no beard), so the character screen can change those colours without touching the clothes.
//   skin   keeps the texture's own light, blush and shade (scaled from the measured skin colour to the chosen one)
//   iris   keeps its own pattern (the chosen colour, as bright as the original was at that texel)
//   hair   keeps its own locks: darker in the creases, a little paler where the paint is lighter than the hair
//          (a soft hairline) - never brighter than the chosen colour allows
//   beard  the same arithmetic as the hair, against the beard's own colour
// A colour's alpha is its strength: 0 shows the texture as it was painted.
// Tools/prepare_character.py repeats this arithmetic for its check renders (tinted): change both together.
Shader "Sidney/Avatar"
{
    Properties
    {
        _MainTex ("Painted colour", 2D) = "white" {}
        _BumpMap ("Normals", 2D) = "bump" {}
        _MaskTex ("Mask: R skin, G iris, B hair, 1-A beard", 2D) = "black" {}
        _SkinColor ("Chosen skin colour (A = strength)", Color) = (1,1,1,0)
        _SkinRef ("Skin colour of the texture", Color) = (1,0.65,0.48,1)
        _EyeColor ("Chosen eye colour (A = strength)", Color) = (1,1,1,0)
        _EyeRef ("Iris colour of the texture", Color) = (0.3,0.2,0.1,1)
        _HairColor ("Chosen hair colour (A = strength)", Color) = (1,1,1,0)
        _HairRef ("Hair colour of the texture", Color) = (0.34,0.2,0.1,1)
        _BeardColor ("Chosen beard colour (A = strength)", Color) = (1,1,1,0)
        _BeardRef ("Beard colour of the texture", Color) = (0.44,0.31,0.22,1)
        _HairContrast ("Hair shading kept", Range(0.2,1)) = 0.65
        _HairShine ("Hair paler where the paint is lighter", Range(0,1)) = 0.35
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
        fixed4 _SkinColor, _SkinRef, _EyeColor, _EyeRef, _HairColor, _HairRef, _BeardColor, _BeardRef;
        half _Glossiness, _HairContrast, _HairShine;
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
            const half3 W = half3(0.299, 0.587, 0.114);
            half3 c = ToGamma(tex2D(_MainTex, IN.uv_MainTex).rgb);
            fixed4 mask = tex2D(_MaskTex, IN.uv_MainTex);
            half3 skin = c * ToGamma(_SkinColor.rgb) / max(ToGamma(_SkinRef.rgb), 0.08);
            c = lerp(c, saturate(skin), mask.r * _SkinColor.a);
            half luma = dot(c, W);
            half3 eye = ToGamma(_EyeColor.rgb) * clamp(luma / max(dot(ToGamma(_EyeRef.rgb), W), 0.06), 0.0, 2.4);
            c = lerp(c, saturate(eye), mask.g * _EyeColor.a);
            half3 chosen = ToGamma(_HairColor.rgb);
            half l = pow(clamp(luma / max(dot(ToGamma(_HairRef.rgb), W), 0.05), 0.05, 4.0), _HairContrast);
            half3 hair = chosen * min(l, 1.0) + (1.0 - chosen) * (saturate(l - 1.0) * _HairShine);
            c = lerp(c, saturate(hair), mask.b * _HairColor.a);
            chosen = ToGamma(_BeardColor.rgb);
            l = pow(clamp(luma / max(dot(ToGamma(_BeardRef.rgb), W), 0.05), 0.05, 4.0), _HairContrast);
            half3 beard = chosen * min(l, 1.0) + (1.0 - chosen) * (saturate(l - 1.0) * _HairShine);
            c = lerp(c, saturate(beard), (1.0 - mask.a) * _BeardColor.a);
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
