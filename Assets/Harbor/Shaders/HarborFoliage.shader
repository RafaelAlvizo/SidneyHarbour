Shader "Harbor/Foliage" {
 Properties {_Color("Tint",Color)=(1,1,1,1) _MainTex("Color",2D)="white"{} _BumpMap("Normal",2D)="bump"{} _AlphaMap("Opacity",2D)="white"{} _Cutoff("Cutoff",Range(0,1))=.42}
 SubShader {Tags{"Queue"="AlphaTest" "RenderType"="TransparentCutout"} Cull Off LOD 200
 CGPROGRAM
 #pragma surface surf Standard alphatest:_Cutoff addshadow fullforwardshadows
 #pragma target 3.0
 sampler2D _MainTex,_BumpMap,_AlphaMap;fixed4 _Color;
 struct Input {float2 uv_MainTex;};
 void surf(Input IN,inout SurfaceOutputStandard o){o.Albedo=tex2D(_MainTex,IN.uv_MainTex).rgb*_Color.rgb;o.Normal=UnpackNormal(tex2D(_BumpMap,IN.uv_MainTex));o.Smoothness=.12;o.Emission=o.Albedo*.09;o.Alpha=tex2D(_AlphaMap,IN.uv_MainTex).a;}
 ENDCG
 } FallBack "Transparent/Cutout/Diffuse"
}
