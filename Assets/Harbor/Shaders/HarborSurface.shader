Shader "Harbor/Surface" {
 Properties { _Color("Tint",Color)=(1,1,1,1) _MainTex("Surface",2D)="white"{} _BumpMap("Surface normal",2D)="bump"{} _BumpStrength("Relief",Range(0,1))=.35 _Scale("Meters",Float)=.5 _Glossiness("Smoothness",Range(0,1))=.2 _Metallic("Metal",Range(0,1))=0 _TextureStrength("Texture strength",Range(0,1))=1 _Saturation("Texture saturation",Range(0,1))=1 }
 SubShader { Tags {"RenderType"="Opaque"} LOD 200
 CGPROGRAM
 #pragma surface surf Standard fullforwardshadows
 #pragma target 3.0
 sampler2D _MainTex,_BumpMap; fixed4 _Color; float _Scale,_Glossiness,_Metallic,_TextureStrength,_Saturation,_BumpStrength;
 struct Input {float3 worldPos;float3 worldNormal;INTERNAL_DATA};
 void surf(Input IN,inout SurfaceOutputStandard o){
 float3 wn=normalize(WorldNormalVector(IN,float3(0,0,1)));float3 w=pow(abs(wn),4);w/=max(.001,w.x+w.y+w.z);
 float3 p=IN.worldPos*_Scale;
 fixed3 tex=tex2D(_MainTex,p.zy).rgb*w.x+tex2D(_MainTex,p.xz).rgb*w.y+tex2D(_MainTex,p.xy).rgb*w.z;
 tex=lerp(dot(tex,float3(.2126,.7152,.0722)).xxx,tex,_Saturation);
 float3 nx=UnpackNormal(tex2D(_BumpMap,p.zy)),ny=UnpackNormal(tex2D(_BumpMap,p.xz)),nz=UnpackNormal(tex2D(_BumpMap,p.xy));
 float3 bump=float3(0,nx.y,nx.x)*w.x+float3(ny.x,0,ny.y)*w.y+float3(nz.x,nz.y,0)*w.z;
 float3 n=normalize(wn+bump*_BumpStrength);
 o.Normal=normalize(float3(dot(n,WorldNormalVector(IN,float3(1,0,0))),dot(n,WorldNormalVector(IN,float3(0,1,0))),dot(n,wn)));
 o.Albedo=lerp(float3(1,1,1),tex,_TextureStrength)*_Color.rgb;o.Metallic=_Metallic;o.Smoothness=_Glossiness;o.Alpha=1;
 }
 ENDCG
 } FallBack "Standard"
}
