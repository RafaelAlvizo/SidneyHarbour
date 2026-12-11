// Cozy storybook sky: a clear saturated blue that softens to a pale aqua horizon, big puffy
// cotton-ball cumulus (flat bases, stacks of round puffs each lit like a little sphere, bright
// cream tops and lilac / pink undersides), a soft sun glow, candy-coloured golden hours and a
// friendly navy night with twinkling stars.
// Update 2.0: _SidneyOvercast (SidWeather, leads the rain) greys the gradient, spreads a soft
// full-dome cloud deck over it and hides the sun disc, moon and stars behind it, so rain never
// falls from a clear blue sky again.
Shader "Sidney/Sky"
{
    Properties
    {
        _ZenithDay ("Zenith (day)", Color) = (0.16, 0.45, 0.88, 1)
        _HorizonDay ("Horizon (day)", Color) = (0.62, 0.86, 0.96, 1)
        _ZenithNight ("Zenith (night)", Color) = (0.015, 0.03, 0.10, 1)
        _HorizonNight ("Horizon (night)", Color) = (0.06, 0.10, 0.22, 1)
        _Dusk ("Dusk glow", Color) = (1.0, 0.52, 0.42, 1)
        _DuskHigh ("Dusk sky", Color) = (0.55, 0.42, 0.75, 1)
        _CloudTex ("Cloud noise", 2D) = "gray" {}
        _Cover ("Cloud cover", Range(0,1)) = 0.42
        _Exposure ("Exposure", Range(0,3)) = 1.0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            fixed4 _ZenithDay, _HorizonDay, _ZenithNight, _HorizonNight, _Dusk, _DuskHigh;
            sampler2D _CloudTex; half _Cover, _Exposure;
            half _SidneyNight, _SidneyCloud, _SidneyRain, _SidneyOvercast;
            half _SidCoastalDusk;
            half3 _SidCoastalHorizon, _SidCoastalUpper, _SidCoastalCloud;
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert (appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.dir = v.vertex.xyz; return o; }
            float hash(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
            float h1(float n) { return frac(sin(n * 127.1) * 43758.5453); }

            // One cumulus: a flat base and a heap of round puffs.  p = (azimuth, elevation) in radians
            // relative to the cloud's base centre, s = size.  Adds its density and sphere-lit shade to the sky's.
            // The flat base trims this cloud only: trimming the running total let a neighbouring cell's
            // higher cloud wipe out everything below its base, cutting clouds off along a cell edge.
            void Cumulus(float2 p, float s, float seed, float3 sunL, inout float dens, inout float shade, inout float under)
            {
                p *= lerp(float2(1, 1), float2(.91, 1.45), _SidCoastalDusk);
                float cd = 0, cs = 0.7;
                [unroll] for (int k = 0; k < 7; k++)
                {
                    float fk = k;
                    float a = h1(seed + fk * 3.1), b = h1(seed + fk * 7.7), c = h1(seed + fk * 11.3);
                    // big puffs low and wide, smaller ones heaped on top
                    float tier = k < 3 ? 0 : (k < 6 ? 1 : 2);
                    float2 o = float2((a - 0.5) * (2.1 - tier * 0.7), 0.25 + tier * 0.42 + b * 0.18) * s;
                    float r = s * (0.5 - tier * 0.09 + c * 0.16);
                    float2 q = (p - o) / r;
                    float d2 = dot(q, q);
                    if (d2 < 1)
                    {
                        float nz = sqrt(1 - d2);
                        float3 n = normalize(float3(q.x, q.y, nz));
                        // the sun lights each puff from its side / top
                        float l = saturate(dot(n, sunL) * 0.6 + 0.45 + q.y * 0.25);
                        float edge = 1 - smoothstep(lerp(.86, .54, _SidCoastalDusk), 1, d2);
                        // in front of the previous puffs if it's nearer the viewer (higher nz) at this pixel
                        float w = edge * (0.6 + 0.4 * nz);
                        if (w > cd * 0.98 || nz > 0.55) { cs = lerp(cs, l, edge); }
                        cd = max(cd, edge);
                    }
                }
                // flat base
                cd *= smoothstep(-0.02 * s, 0.06 * s, p.y);
                if (cd > dens) shade = lerp(shade, cs, cd);
                dens = max(dens, cd);
                under = max(under, (1 - smoothstep(0.0, 0.5 * s, p.y)) * cd);
            }

            half4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 s = normalize(_WorldSpaceLightPos0.xyz);
                float night = saturate(_SidneyNight);
                float oc = saturate(_SidneyOvercast);
                float sunH = s.y;
                float day = 1 - night;
                float h = saturate(d.y);
                float grad = pow(1 - h, 2.6);
                half3 zen = lerp(_ZenithNight.rgb, _ZenithDay.rgb, day);
                half3 hor = lerp(_HorizonNight.rgb, _HorizonDay.rgb, day);
                // overcast: the blue softens to a pale grey-blue (a dull, still friendly navy at night)
                half3 horO = lerp(half3(0.12, 0.13, 0.19), half3(0.76, 0.79, 0.83), day);
                zen = lerp(zen, lerp(half3(0.06, 0.07, 0.12), half3(0.56, 0.61, 0.69), day), oc);
                hor = lerp(hor, horO, oc);
                half3 col = lerp(zen, hor, grad);
                // candy sunset: peach near the sun, lavender higher up (only a hint of it through a deck)
                float sd = saturate(dot(d, s));
                float duskAmt = saturate(1 - abs(sunH) * 3.2) * saturate(1.2 - night * 0.6) * (1 - 0.75 * oc);
                float clearSky = (1 - oc) * (1 - oc);
                col = lerp(col, _DuskHigh.rgb, duskAmt * 0.4 * (1 - grad));
                col += _Dusk.rgb * duskAmt * grad * (0.5 + 0.8 * pow(sd, 2.5));
                if (d.y < 0) col = lerp(hor, hor * 0.85, saturate(-d.y * 5));
                half3 coastSky = lerp(_SidCoastalHorizon, _SidCoastalUpper, smoothstep(-0.02, 0.40, d.y));
                col = lerp(col, coastSky, _SidCoastalDusk * .94);
                // soft sun: a cream disc with a wide friendly halo
                float disc = smoothstep(0.9985, 0.9992, sd);
                col += half3(1.0, 0.95, 0.8) * (disc * 3 + pow(sd, 60) * 0.55 + pow(sd, 6) * 0.14) * day * saturate(sunH * 8 + 0.6) * clearSky;
                // stars + moon
                float3 sp = floor(d * 300);
                float star = step(0.9965, hash(sp)) * night * smoothstep(0.05, 0.3, h) * clearSky;
                col += star * (0.7 + 0.5 * sin(_Time.y * 2.5 + hash(sp + 3) * 20)) * half3(1, 0.95, 0.8);
                float md = saturate(dot(d, -s));
                col += half3(1.0, 0.96, 0.85) * (smoothstep(0.9988, 0.9992, md) * 1.6 + pow(md, 90) * 0.25) * night * clearSky;

                // ---- overcast deck: one soft grey ceiling over the whole dome, mottled by the cloud noise,
                // broken into patches while it gathers and closing completely as the rain sets in
                // (always evaluated: sampling inside a branch would break the texture gradients; deckA is 0 on a clear day)
                float2 duv = d.xz / (max(d.y, 0) + 0.1) * 0.12;
                float m = tex2D(_CloudTex, duv * 0.5 + _Time.y * float2(0.0026, 0.0011)).r * 0.65
                        + tex2D(_CloudTex, duv * 1.6 - _Time.y * float2(0.0009, 0.0017) + 0.53).r * 0.35;
                float t = 0.8 - 0.62 * oc;
                float cov = max(smoothstep(t - 0.08, t + 0.08, m), smoothstep(0.82, 1.0, oc));
                // thicker cloud is a little darker, rain bellies darker still; a faint warm hint at dusk
                half shadeD = 1 - 0.32 * smoothstep(0.35, 0.8, m) - 0.14 * _SidneyRain;
                half3 deckCol = lerp(half3(0.075, 0.08, 0.12), half3(0.79, 0.81, 0.86), day) * shadeD;
                deckCol = lerp(deckCol, half3(0.86, 0.66, 0.64) * (0.55 + 0.45 * day), duskAmt * 0.3);
                // where the sun is behind thin cloud the deck glows a little
                deckCol += half3(1, 0.95, 0.85) * pow(sd, 10) * 0.18 * day * saturate(sunH * 6 + 0.4) * (1 - 0.6 * cov);
                // melt into the horizon haze, never below it
                deckCol = lerp(horO, deckCol, smoothstep(0.0, 0.22, d.y));
                float deckA = cov * saturate(oc * 1.6) * smoothstep(-0.02, 0.05, d.y);
                col = lerp(col, deckCol, deckA);

                // ---- cumulus: a ring of puffy clouds round the horizon plus a few scattered higher up
                float cover = saturate(_Cover + _SidneyCloud * 0.8);
                float az = atan2(d.z, d.x) + _Time.y * 0.0012;            // they drift very slowly
                float el = asin(clamp(d.y, -1, 1));
                // Break up the round outlines with the sky's own continuous cloud noise.
                if (_SidCoastalDusk > 0)
                {
                    float2 bankUv = float2(d.x + d.z * .71, d.y) * 2.7;
                    el += (tex2D(_CloudTex, bankUv).r - .5) * .062 * _SidCoastalDusk;
                }
                float3 sunL = normalize(float3(-sin(atan2(s.z, s.x) - az) * 0.9, saturate(s.y + 0.35), 0.55));
                float dens = 0, shade = 0.7, under = 0;
                const float CELL = 6.2831853 / 15;           // a whole number of cells round the sky: no seam
                float ci = floor(az / CELL);
                [unroll] for (int j = -1; j <= 1; j++)
                {
                    float cell = ci + j;
                    float seed = (cell - 15 * floor(cell / 15)) * 1.731 + 4.2;
                    float present = step(h1(seed + 0.5), 0.35 + cover * 0.8);
                    if (present > 0)
                    {
                        float size = 0.07 + 0.09 * h1(seed + 1.7) + cover * 0.04;
                        float cx = (cell + 0.3 + 0.4 * h1(seed + 2.9)) * CELL;
                        float baseEl = 0.035 + 0.11 * h1(seed + 3.3);
                        float2 p = float2((az - cx) * cos(baseEl), el - baseEl);
                        Cumulus(p, size, seed, sunL, dens, shade, under);
                    }
                }
                // a second, higher and sparser layer
                const float CELL2 = 6.2831853 / 9;
                float az2 = az * 1.0 + 0.37;
                float ci2 = floor(az2 / CELL2);
                [unroll] for (int j2 = -1; j2 <= 1; j2++)
                {
                    float cell = ci2 + j2;
                    float seed = (cell - 9 * floor(cell / 9)) * 2.913 + 17.0;
                    if (h1(seed + 0.5) < 0.25 + cover * 0.6)
                    {
                        float baseEl = 0.22 + 0.3 * h1(seed + 3.3);
                        float size = (0.05 + 0.05 * h1(seed + 1.7)) * (1 - baseEl * 0.5);
                        float cx = (cell + 0.25 + 0.5 * h1(seed + 2.9)) * CELL2;
                        float2 p = float2((az2 - cx) * cos(baseEl), el - baseEl);
                        Cumulus(p, size, seed, sunL, dens, shade, under);
                    }
                }
                // soft wisps from the old noise for texture on overcast days
                float2 cuv = d.xz / (d.y + 0.14) * 0.22;
                float n = tex2D(_CloudTex, cuv * 0.45 + _Time.y * float2(0.0016, 0.0007)).r * 0.6 + tex2D(_CloudTex, cuv * 1.3 + 0.31).r * 0.4;
                float wisp = smoothstep(1.05 - cover * 0.55, 1.2 - cover * 0.55, n) * smoothstep(0.0, 0.15, d.y) * 0.85;
                dens = max(dens, wisp); shade = lerp(shade, 0.8, wisp * (1 - dens));
                // the storybook puffs sink into the deck as it closes
                dens *= 1 - 0.75 * smoothstep(0.45, 1.0, oc);

                // night: moonlit clouds just above the sky's own blue (they used to glow a pale lavender against it)
                half3 cTop = lerp(half3(0.12, 0.15, 0.27), half3(1.0, 0.995, 0.98), day);
                half3 cMid = lerp(half3(0.075, 0.095, 0.19), half3(0.86, 0.89, 0.98), day);
                half3 cUnder = lerp(half3(0.04, 0.05, 0.12), half3(0.72, 0.76, 0.93), day);
                // golden hour: peach tops, rose-pink bellies (like the references)
                cTop = lerp(cTop, half3(1.0, 0.86, 0.68), duskAmt * 0.85);
                cMid = lerp(cMid, half3(1.0, 0.7, 0.66), duskAmt * 0.8);
                cUnder = lerp(cUnder, half3(0.86, 0.55, 0.68), duskAmt * 0.8);
                half3 cloudCol = shade > 0.55 ? lerp(cMid, cTop, smoothstep(0.55, 0.85, shade)) : lerp(cUnder, cMid, smoothstep(0.2, 0.55, shade));
                cloudCol = lerp(cloudCol, cUnder, under * 0.35);
                cloudCol = lerp(cloudCol, cloudCol * 0.7 + 0.08, _SidneyRain);
                half3 blush = _SidCoastalCloud * lerp(half3(.77,.74,.93), half3(1.1,1.04,.99), shade);
                cloudCol = lerp(cloudCol, blush, _SidCoastalDusk * .92);
                cloudCol = lerp(cloudCol, deckCol * 1.06, oc * 0.6);
                // silver lining toward the sun (none once the deck hides it), and a cool one round the moon at night
                cloudCol += half3(1, 0.93, 0.8) * pow(sd, 12) * 0.35 * day * (1 - oc);
                cloudCol += half3(0.55, 0.62, 0.8) * pow(md, 10) * 0.3 * night * (1 - oc) * saturate(shade);
                // far clouds fade into the horizon haze
                float haze = saturate(1 - el * 6);
                cloudCol = lerp(cloudCol, hor + _Dusk.rgb * duskAmt * 0.3, haze * 0.25);
                col = lerp(col, cloudCol, saturate(dens) * smoothstep(-0.01, 0.02, d.y));
                return half4(col * _Exposure, 1);
            }
            ENDCG
        }
    }
}
