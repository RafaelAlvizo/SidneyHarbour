// Repaints the coloured panels of a Meshy export (car body / boat hull) while keeping the
// supplied texture's painted shading, windows, chrome, tyres, wood and luggage.
// Quality pass (Oct 2026): the panel mask is now decided per pixel from the texture itself.
// The earlier mask was one texel sampled per mesh corner and stored as a 0/1 vertex colour;
// on Meshy's patchwork UV atlas that left whole triangles unpainted (camouflage blotches),
// and multiplying a sage-green base by the paint colour turned the rest muddy.
Shader "Sidney/Meshy Paint"
{
    Properties
    {
        _MainTex ("Original base colour", 2D) = "white" {}
        _BumpMap ("Original normals", 2D) = "bump" {}
        _MetallicGlossMap ("Metallic / smoothness", 2D) = "white" {}
        _Paint ("Panel colour (sRGB, A = strength; 0 keeps the original)", Color) = (1,1,1,0)
        _Key ("Panel key: 0 = green dominant, 1 = blue/teal dominant", Float) = 0
        _KeyLow ("Key margin where painting starts", Float) = 0.012
        _KeyHigh ("Key margin where painting is full", Float) = 0.03
        _KeyLuma ("Average luma of the original panels", Float) = 0.4
        _BandAxis ("Object-space up axis for the paint band", Vector) = (0,1,0,0)
        _BandMin ("Band bottom (object units)", Float) = -100000
        _BandMax ("Band top (object units)", Float) = 100000
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        #pragma multi_compile_instancing
        sampler2D _MainTex, _BumpMap, _MetallicGlossMap;
        fixed4 _Paint;
        half _Key, _KeyLow, _KeyHigh, _KeyLuma, _BandMin, _BandMax;
        float4 _BandAxis;
        struct Input { float2 uv_MainTex; float band; };

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float h = dot(v.vertex.xyz, _BandAxis.xyz);
            // soft 3 cm edges so the band never cuts a hard line across a panel
            o.band = smoothstep(_BandMin - 0.03, _BandMin + 0.03, h) * (1 - smoothstep(_BandMax - 0.03, _BandMax + 0.03, h));
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 base = tex2D(_MainTex, IN.uv_MainTex);
            half3 c = base.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            c = LinearToGammaSpace(c);       // the key thresholds were measured on the sRGB texture
            #endif
            half margin = _Key < 0.5 ? c.g - max(c.r, c.b) : min(c.b, c.g) - c.r - 0.06;
            half mask = smoothstep(_KeyLow, _KeyHigh, margin) * smoothstep(0.1, 0.18, max(c.g, c.b)) * IN.band * _Paint.a;
            // keep the original's painted light and shade, in the new colour
            half luma = dot(c, half3(0.299, 0.587, 0.114));
            half3 pc = _Paint.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            pc = LinearToGammaSpace(pc);     // colour properties arrive linearised
            #endif
            half3 paint = pc * clamp(luma / max(_KeyLuma, 0.05), 0.45, 1.5);
            #ifndef UNITY_COLORSPACE_GAMMA
            paint = GammaToLinearSpace(saturate(paint));
            #endif
            o.Albedo = lerp(base.rgb, paint, mask);
            o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));
            fixed4 packed = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            o.Metallic = packed.r * (1 - mask);
            o.Smoothness = lerp(packed.a, max(packed.a, 0.42), mask);   // fresh paint has a soft sheen
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
