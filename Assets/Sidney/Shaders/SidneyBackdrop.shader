// Distant islands and mountains: lit by the sun, with their own gentle aerial
// perspective instead of the scene fog (which would hide them completely).
// Quality pass: 'nofog' has no effect on the deferred path, where the post-processing fog covers every
// depth pixel, so the hills got both hazes and washed out to the fog colour. They now render forward,
// just after the opaque queue (after the deferred fog), with only their own haze.
Shader "Sidney/Backdrop"
{
    Properties { _Color ("Tint", Color) = (1,1,1,1) _Haze ("Haze per km", Range(0,1)) = 0.16 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Transparent-499" }
        ZWrite On
        CGPROGRAM
        #pragma surface surf Lambert nofog vertex:vert exclude_path:deferred exclude_path:prepass
        #pragma target 3.0
        fixed4 _Color; half _Haze; half _SidneyNight;
        struct Input { float4 color : COLOR; float dist; };
        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
            o.dist = distance(wp, _WorldSpaceCameraPos) * 0.001;
            o.color = v.color;
        }
        void surf (Input IN, inout SurfaceOutput o)
        {
            half3 c = IN.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            c = GammaToLinearSpace(c);
            #endif
            half haze = saturate(1 - exp(-IN.dist * _Haze * 1.6));
            half3 fogc = unity_FogColor.rgb;
            o.Albedo = c * _Color.rgb * (1 - haze);
            o.Emission = fogc * haze * 0.95;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
