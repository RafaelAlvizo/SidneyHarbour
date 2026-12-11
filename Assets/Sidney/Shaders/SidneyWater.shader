// Coastal water: two scrolling normal maps, depth/shore colour from vertex
// colour (R = shallowness, A = foam), fresnel reflection from the sky probe,
// gentle vertex swell.
Shader "Sidney/Water"
{
    Properties
    {
        _Deep ("Deep colour", Color) = (0.03, 0.15, 0.19, 1)
        _Shallow ("Shallow colour", Color) = (0.12, 0.33, 0.33, 1)
        _NormalMap ("Ripples", 2D) = "bump" {}
        _Scale1 ("Ripple scale 1 (m)", Float) = 9
        _Scale2 ("Ripple scale 2 (m)", Float) = 3.2
        _Strength ("Ripple strength", Range(0,2)) = 0.55
        _Smooth ("Smoothness", Range(0,1)) = 0.94
        _Swell ("Swell height", Float) = 0.06
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard vertex:vert fullforwardshadows
        #pragma target 3.5
        sampler2D _NormalMap; fixed4 _Deep, _Shallow; half _Scale1, _Scale2, _Strength, _Smooth, _Swell;
        half _SidneyNight, _SidCoastalWater, _SidCoastalDusk;
        half3 _SidCoastalHorizon, _SidCoastalCloud;
        struct Input { float3 worldPos; float4 color : COLOR; float3 viewDir; };
        void vert (inout appdata_full v)
        {
            float3 p = mul(unity_ObjectToWorld, v.vertex).xyz;
            float t = _Time.y;
            v.vertex.y += (sin(p.x * 0.11 + t * 0.7) * 0.6 + sin(p.z * 0.17 - t * 0.55) * 0.4 + sin((p.x + p.z) * 0.37 + t * 1.1) * 0.25) * _Swell * (1 - v.color.r * 0.7) * (1 - .75 * _SidCoastalWater);
        }
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float t = _Time.y;
            float2 p = IN.worldPos.xz;
            half3 n1 = UnpackNormal(tex2D(_NormalMap, p / _Scale1 + float2(t * 0.012, t * 0.007)));
            half3 n2 = UnpackNormal(tex2D(_NormalMap, p / _Scale2 + float2(-t * 0.021, t * 0.017)));
            half3 n3 = UnpackNormal(tex2D(_NormalMap, p / 41.0 + float2(t * 0.003, -t * 0.004)));
            half3 n = normalize(half3((n1.xy + n2.xy * 0.7 + n3.xy * 1.2) * _Strength, 1));
            o.Normal = n;
            half shallow = saturate(IN.color.r);
            half fres = pow(1 - saturate(dot(normalize(IN.viewDir), n)), 4);
            half3 body = lerp(_Deep.rgb, _Shallow.rgb, smoothstep(0.0, 0.85, shallow));
            // lapping foam: a thin, noise-broken band hugging the shore that slowly breathes
            half breathe = 0.5 + 0.5 * sin(t * 0.8 + p.x * 0.05 + p.y * 0.04);
            half edge = IN.color.a * (0.75 + 0.25 * breathe);
            // cartoon foam: crisp white lace along the shore
            half foam = smoothstep(0.5, 0.56, edge + (n1.x + n2.y + n3.x) * 0.3);
            // stylised sparkles drifting on the surface
            // quality pass: sparkles and the mirror-like gloss fade with distance; far off, each glint was
            // smaller than a pixel and crawled / strobed through the bloom as the camera moved
            half far = saturate(distance(IN.worldPos, _WorldSpaceCameraPos) / 70.0);
            half spark = smoothstep(0.86, 0.9, n1.x * n2.y + n3.x * 0.5 + 0.5) * (1 - _SidneyNight) * (1 - shallow * 0.5) * (1 - far);
            o.Albedo = lerp(body * (1 - fres * 0.35), half3(0.97, 0.99, 1.0), foam);
            o.Smoothness = lerp(lerp(_Smooth, 0.82, far), 0.2, foam);
            o.Metallic = 0.0;
            o.Emission = body * 0.28 * (1 - _SidneyNight * 0.8) + foam * 0.12 * (1 - _SidneyNight * 0.7) + spark * 0.6;
            if (_SidCoastalWater > 0)
            {
                // Long, rounded wave fronts. Suppress subpixel crests in the distance.
                float phase = p.y * 2.7 + sin(p.x * .58 + p.y * .24) * 1.3 - t * .38;
                float crossing = p.x * .94 - p.y * 1.69 + sin(p.y * .42) + t * .23;
                half band = .5 + .28 * sin(phase) + .22 * sin(crossing);
                half resolved = 1 - smoothstep(.3, 1.8, fwidth(phase));
                half2 slope = half2(.024 * cos(crossing), .035 * cos(phase) + .016 * sin(crossing)) * resolved;
                half3 rounded = normalize(half3(slope, 1));
                half paleEdge = smoothstep(.34, .9, edge) * .30;
                half3 sea = lerp(half3(.067,.185,.207), half3(.195,.38,.36), shallow);
                sea = lerp(sea, half3(.65,.79,.72), paleEdge);
                half reflectSky = .035 + .25 * pow(1 - saturate(dot(normalize(IN.viewDir), rounded)), 3);
                half3 reflection = lerp(_SidCoastalCloud, _SidCoastalHorizon, band * resolved);
                half3 light = sea * .17 * (1 - _SidneyNight) + reflection * reflectSky * _SidCoastalDusk;
                o.Albedo = lerp(o.Albedo, sea, _SidCoastalWater);
                o.Normal = normalize(lerp(o.Normal, rounded, _SidCoastalWater));
                o.Smoothness = lerp(o.Smoothness, .66 - paleEdge * .22, _SidCoastalWater);
                o.Emission = lerp(o.Emission, light, _SidCoastalWater);
            }
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
