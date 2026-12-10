Shader "Hidden/Sidney/DriveCinema"
{
    Properties { _MainTex ("Frame", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment grade
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half4 grade(v2f_img i) : SV_Target
            {
                if (i.uv.y < .095 || i.uv.y > .905) return half4(0,0,0,1);
                half3 rgb = tex2D(_MainTex, i.uv).rgb;
                half luma = dot(rgb, half3(.2126,.7152,.0722));
                rgb = lerp(luma.xxx, rgb, .87);
                rgb = (rgb - .45) * 1.07 + .45;
                rgb += lerp(half3(-.012,.008,.018), half3(.035,.014,-.014), saturate(luma));
                float2 edge = (i.uv - .5) * 2;
                rgb *= 1 - .09 * dot(edge, edge);
                return half4(saturate(rgb),1);
            }
            ENDCG
        }
    }
}
