Shader "Hidden/Sidney/DriveCinema"
{
    Properties
    {
        _MainTex ("Frame", 2D) = "white" {}
        _Blend ("Cinematic blend", Range(0, 1)) = 0
    }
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
            float _Blend;
            half4 grade(v2f_img i) : SV_Target
            {
                if (min(i.uv.y, 1 - i.uv.y) < .095 * _Blend) return half4(0,0,0,1);
                half3 original = tex2D(_MainTex, i.uv).rgb;
                half3 rgb = original;
                half luma = dot(rgb, half3(.2126,.7152,.0722));
                rgb = lerp(luma.xxx, rgb, .87);
                rgb = (rgb - .45) * 1.07 + .45;
                rgb += lerp(half3(-.012,.008,.018), half3(.035,.014,-.014), saturate(luma));
                float2 edge = (i.uv - .5) * 2;
                rgb *= 1 - .09 * dot(edge, edge);
                return half4(lerp(original, saturate(rgb), _Blend),1);
            }
            ENDCG
        }
    }
}
