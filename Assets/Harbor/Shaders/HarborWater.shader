Shader "Harbor/Water" {
 Properties{ _Color("Deep water",Color)=(.055,.23,.25,1) }
 SubShader {Tags{"RenderType"="Opaque"} LOD 250
 CGPROGRAM
 #pragma surface surf Standard fullforwardshadows vertex:vert
 #pragma target 3.0
 fixed4 _Color;
 struct Input{float3 worldPos;float3 viewDir;};
 void vert(inout appdata_full v){float3 p=mul(unity_ObjectToWorld,v.vertex).xyz;v.vertex.y+=(sin(p.x*.45+_Time.y*.6)+sin(p.z*.7+_Time.y*.4))*.025;}
 void surf(Input IN,inout SurfaceOutputStandard o){float2 p=IN.worldPos.xz;
 float t=_Time.y;
 float a=sin(p.x*.71+p.y*.29+t*.62)*.043+sin(p.x*2.43-p.y*.52+t*.91)*.018+sin(p.x*7.7+p.y*2.9-t*1.32)*.008;
 float b=cos(p.x*.43+p.y*.93+t*.55)*.037+cos(p.y*2.17+p.x*.41-t*.82)*.016+cos(p.y*6.9-p.x*3.7+t*1.47)*.008;
 o.Normal=normalize(float3(a,b,1));float f=pow(1-saturate(dot(normalize(IN.viewDir),o.Normal)),3);
 o.Albedo=lerp(_Color.rgb*.48,float3(.07,.13,.14),f*.25);o.Smoothness=.90;o.Metallic=.05;o.Occlusion=1;o.Alpha=1;}
 ENDCG
 } FallBack "Standard"
}
