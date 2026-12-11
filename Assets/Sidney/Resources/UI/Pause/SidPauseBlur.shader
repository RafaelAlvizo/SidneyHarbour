// The pause menu's backdrop (SidPauseBlur): one pass of a separable Gaussian blur, 9 taps folded into 5 bilinear fetches.
// _Dir is the step in texels along the pass's axis ((1, 0) across, (0, 1) down); SidPauseBlur runs it across and down, twice, on a
// quarter-size copy of the frame.
Shader "Hidden/Sidney/PauseBlur"
{
    Properties { _MainTex ("Source", 2D) = "white" {} }

    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex;
    float4 _MainTex_TexelSize;
    float2 _Dir;

    fixed4 frag (v2f_img i) : SV_Target
    {
        float2 o1 = _Dir * _MainTex_TexelSize.xy * 1.3846153846;
        float2 o2 = _Dir * _MainTex_TexelSize.xy * 3.2307692308;
        fixed4 c = tex2D(_MainTex, i.uv) * 0.2270270270;
        c += tex2D(_MainTex, i.uv + o1) * 0.3162162162;
        c += tex2D(_MainTex, i.uv - o1) * 0.3162162162;
        c += tex2D(_MainTex, i.uv + o2) * 0.0702702703;
        c += tex2D(_MainTex, i.uv - o2) * 0.0702702703;
        return c;
    }
    ENDCG

    SubShader
    {
        ZTest Always Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            ENDCG
        }
    }
    Fallback Off
}
