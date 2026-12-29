// The Star Theater's lit pieces (marquee bulbs, globe lamps, the lit walls behind the doors, the ticket desk's monitor,
// the sign's lettering): the vertex colour, lit like the rest of the town, plus the same colour given off as light.
// _Glow: how much light it gives off (above 1.25 it blooms); _GlowDay: the part of it left by day (street pieces).
// _House: how far it goes down with the house lights while a film runs (SidTheater drives the global _SidneyShow, 0..1).
Shader "Sidney/ShowGlow"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Glow ("Light given off", Range(0, 6)) = 1
        _GlowDay ("Light by day (x night)", Range(0, 1)) = 1
        _House ("Dims with the house lights", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Lambert fullforwardshadows addshadow exclude_path:deferred exclude_path:prepass
        #pragma target 3.0
        #pragma multi_compile_instancing
        fixed4 _Color; half _Glow, _GlowDay, _House; half _SidneyNight, _SidneyShow;
        struct Input { float4 color : COLOR; };
        void surf (Input IN, inout SurfaceOutput o)
        {
            half3 vc = IN.color.rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
            vc = GammaToLinearSpace(vc);
            #endif
            vc *= _Color.rgb;
            o.Albedo = vc * 0.6;
            o.Emission = vc * _Glow * lerp(_GlowDay, 1, saturate(_SidneyNight)) * (1 - _House * saturate(_SidneyShow));
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
