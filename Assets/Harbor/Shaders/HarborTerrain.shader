Shader "Harbor/Headland" {
 Properties { _MainTex("Grass",2D)="white"{} _RockTex("Sandstone",2D)="white"{} }
 SubShader {Tags{"RenderType"="Opaque"} LOD 180
 CGPROGRAM
 #pragma surface surf Standard fullforwardshadows
 #pragma target 3.0
 sampler2D _MainTex,_RockTex;
 struct Input{float3 worldPos;float3 worldNormal;};
 void surf(Input IN,inout SurfaceOutputStandard o){
 float3 p=IN.worldPos;float blend=smoothstep(.60,.95,IN.worldNormal.y)*smoothstep(0,13,p.y);
 float3 grass=tex2D(_MainTex,p.xz*.035).rgb;grass=lerp(dot(grass,float3(.21,.72,.07)).xxx,grass,.45)*float3(.45,.56,.30);
 float3 rock=tex2D(_RockTex,p.xz*.022+p.xy*.009).rgb*float3(.60,.62,.55);
 o.Albedo=lerp(rock,grass,blend);o.Smoothness=.08;o.Alpha=1;
 }
 ENDCG
 } FallBack "Standard"
}
