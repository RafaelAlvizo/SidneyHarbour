// Town Planner (dev mode) accessibility preview. Full-screen filter used by SidPlannerVisionFx.
// Modes: 1 protanopia, 2 deuteranopia, 3 tritanopia (Machado, Oliveira & Fernandes 2009, severity 1.0),
// 4 greyscale, 5 low vision (blur), 6 older eyes (mild blur, yellowed lens, lower contrast).
Shader "Hidden/SidPlanner/Vision"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _Mode ("Mode", Float) = 0
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Mode;

            float3 Blur(float2 uv, float r)
            {
                float2 d = _MainTex_TexelSize.xy * r;
                float3 c = tex2D(_MainTex, uv).rgb * 4.0;
                c += tex2D(_MainTex, uv + float2(d.x, 0)).rgb * 2.0;
                c += tex2D(_MainTex, uv - float2(d.x, 0)).rgb * 2.0;
                c += tex2D(_MainTex, uv + float2(0, d.y)).rgb * 2.0;
                c += tex2D(_MainTex, uv - float2(0, d.y)).rgb * 2.0;
                c += tex2D(_MainTex, uv + d).rgb;
                c += tex2D(_MainTex, uv - d).rgb;
                c += tex2D(_MainTex, uv + float2(d.x, -d.y)).rgb;
                c += tex2D(_MainTex, uv + float2(-d.x, d.y)).rgb;
                return c / 16.0;
            }

            fixed4 frag(v2f_img i) : SV_Target
            {
                float4 src = tex2D(_MainTex, i.uv);
                float3 c = src.rgb;
                float m = _Mode;
                if (m > 0.5 && m < 1.5)
                    c = mul(float3x3(0.152286, 1.052583, -0.204868, 0.114503, 0.786281, 0.099216, -0.003882, -0.048116, 1.051998), c);
                else if (m > 1.5 && m < 2.5)
                    c = mul(float3x3(0.367322, 0.860646, -0.227968, 0.280085, 0.672501, 0.047413, -0.011820, 0.042940, 0.968881), c);
                else if (m > 2.5 && m < 3.5)
                    c = mul(float3x3(1.255528, -0.076749, -0.178779, -0.078411, 0.930809, 0.147602, 0.004733, 0.691367, 0.303900), c);
                else if (m > 3.5 && m < 4.5)
                    c = dot(c, float3(0.299, 0.587, 0.114)).xxx;
                else if (m > 4.5 && m < 5.5)
                    c = (Blur(i.uv, 2.5) + Blur(i.uv, 5.0)) * 0.5;
                else if (m > 5.5)
                {
                    c = lerp(c, Blur(i.uv, 1.6), 0.75);
                    c = lerp(c, dot(c, float3(0.299, 0.587, 0.114)).xxx, 0.15);
                    c *= float3(1.0, 0.95, 0.80);
                    c = c * 0.84 + 0.07;
                }
                return float4(saturate(c), src.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
