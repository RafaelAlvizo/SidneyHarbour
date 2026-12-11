// Project the neutral finish patterns in metres. The Stitchery's authored UV0 is XZ
// (degenerate on vertical walls). Its vertex colours identify the original painted parts.
Shader "Sidney/Coastal Finishes"
{
    Properties
    {
        [Enum(Storefront,0,Plaster,1,Sage,2,Timber,3,Roof,4)] _Finish ("Surface", Float) = 0
        [NoScaleOffset] _Grain ("Plaster / timber / slate (RGB)", 2D) = "gray" {}
        _Cream ("Lime plaster", Color) = (.91,.85,.73,1)
        _Honey ("Oiled timber", Color) = (.70,.48,.29,1)
        _Sage ("Sage paint", Color) = (.54,.62,.47,1)
        _Slate ("Harbour slate", Color) = (.34,.44,.55,1)
        _Detail ("Grain contrast", Range(0,1)) = .65
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        #pragma multi_compile_instancing
        sampler2D _Grain;
        half4 _Cream, _Honey, _Sage, _Slate;
        half _Finish, _Detail, _SidCoastalDusk;
        struct Input { float3 worldPos; float3 worldNormal; float4 color : COLOR; };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            half3 vc = IN.color.rgb;
            half3 c = vc / max(max(vc.r, vc.g), max(vc.b, .001));
            // Ratio tests survive the face shading that the kit stores in vertex colour.
            half cream = step(.83, c.g) * step(.70, c.b) * (1-step(.967, c.g)) * step(.99, c.r);
            half wood = step(.967, c.g) * step(.83, c.b) * step(.99, c.r);
            half sage = max(step(c.r + .018, c.g) * step(c.b + .04, c.g),
                step(c.g + .12, c.b) * step(c.b + .18, c.r));
            half roof = step(c.g + .09, c.b) * step(c.r + .11, c.b) * (1-step(.63, vc.b));
            half pane = step(.98, c.r) * step(.84, c.g) * (1-step(.94, c.g)) * (1-step(.67, c.b));
            if (_Finish > .5)
            {
                cream = _Finish < 1.5;
                sage = _Finish > 1.5 && _Finish < 2.5;
                wood = _Finish > 2.5 && _Finish < 3.5;
                roof *= step(3.5, _Finish);
                pane = 0;
            }
            float3 p = IN.worldPos;
            float3 normal = abs(IN.worldNormal);
            float u = normal.x > normal.z ? p.z : p.x;
            float2 wallUv = normal.y > .85 ? p.xz : float2(u, p.y);
            half plaster = tex2D(_Grain, wallUv / 1.65).r;
            float2 timberUv = wallUv;
            // The shop's upper fascia runs across the posts.
            if (_Finish < .5 && p.y > 3.4) timberUv = timberUv.yx;
            half grain = tex2D(_Grain, timberUv / float2(.88, 1.7)).g;
            // Lay shingle courses perpendicular to each roof's pitch.
            float ridge = normal.x > normal.z ? p.z : p.x;
            half shingle = tex2D(_Grain, float2(ridge / 2.6, p.y / 1.1)).b;
            half3 base = vc;
            #ifndef UNITY_COLORSPACE_GAMMA
            base = GammaToLinearSpace(base);
            #endif
            base = lerp(base, _Cream.rgb * (1 + (plaster - .5) * _Detail), cream);
            base = lerp(base, _Honey.rgb * (1 + (grain - .5) * .83 * _Detail), wood);
            base = lerp(base, _Sage.rgb * (1 + (grain - .5) * .45 * _Detail), sage);
            base = lerp(base, _Slate.rgb * (1 + (shingle - .5) * 1.45 * _Detail), roof);
            o.Albedo = base;
            o.Smoothness = .23 + sage * .09;
            o.Occlusion = lerp(.78, 1, IN.color.a);
            o.Emission = pane * _SidCoastalDusk * half3(.46, .21, .055);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
