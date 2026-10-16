// Decorating ghost: the piece in your hands, see-through and tinted (sage = it fits, coral = it
// doesn't) while keeping its own painted colours (the texture's average x vertex colour, as
// Sidney/Lit draws it) so it still reads as the real sofa or lamp.  A depth pre-pass keeps the
// translucent body from showing its own insides.  _Flat = 1 draws an unlit tinted shape instead
// (the footprint outline and the keep-clear floor marks), its alpha from the vertex colour.
// The piece's own texture and tint arrive per material slot through a MaterialPropertyBlock.
Shader "Sidney/Ghost"
{
    Properties
    {
        _MainTex ("Albedo (from the piece's material)", 2D) = "white" {}
        _Color ("Base tint (from the piece's material)", Color) = (1,1,1,1)
        _Tint ("Ghost tint (A = opacity)", Color) = (0.42,0.8,0.6,0.62)
        _TintAmount ("Tint strength", Range(0,1)) = 0.4
        _Flat ("Flat shape (outline)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+20" "RenderType"="Transparent" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" }
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex; float4 _MainTex_ST;
        fixed4 _Color, _Tint;
        half _TintAmount, _Flat;
        struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; float3 wn : TEXCOORD1; float3 wp : TEXCOORD2; };
        v2f vert (appdata v)
        {
            v2f o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = TRANSFORM_TEX(v.uv, _MainTex);
            o.color = v.color;
            o.wn = UnityObjectToWorldNormal(v.normal);
            o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
            return o;
        }
        ENDCG
        // depth only, so the far side of the piece never shows through its near side
        Pass
        {
            Name "GhostDepth"
            ZWrite On ColorMask 0 Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            fixed4 fragDepth (v2f i) : SV_Target { clip(0.5 - _Flat); return 0; }
            ENDCG
        }
        Pass
        {
            Name "GhostColour"
            Tags { "LightMode"="ForwardBase" }
            ZWrite Off ZTest LEqual Cull Back
            Blend SrcAlpha OneMinusSrcAlpha
            Offset -1, -1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            fixed4 frag (v2f i) : SV_Target
            {
                if (_Flat > 0.5) return fixed4(_Tint.rgb * i.color.rgb, _Tint.a * i.color.a);
                half3 avg = tex2Dlod(_MainTex, float4(i.uv, 0, 12)).rgb;      // whole-texture average, like Sidney/Lit
                half3 vc = i.color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                vc = GammaToLinearSpace(vc);
                #endif
                half3 base = avg * _Color.rgb * vc;
                half3 n = normalize(i.wn);
                // soft, mostly view-independent shading so the ghost looks the same day and night
                half wrap = saturate(dot(n, normalize(half3(0.35, 0.85, -0.4))) * 0.5 + 0.5);
                half3 lit = base * (0.62 + 0.5 * wrap);
                half3 v = normalize(_WorldSpaceCameraPos - i.wp);
                half rim = pow(1 - saturate(dot(n, v)), 2.5);
                half3 col = lerp(lit, _Tint.rgb, _TintAmount) + _Tint.rgb * rim * 0.55;
                return fixed4(col, saturate(_Tint.a + rim * 0.25));
            }
            ENDCG
        }
    }
    FallBack Off
}
