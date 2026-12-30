// The arrival highlight (SidArrivalHighlight): the place a teleport brought you to lights up for a few seconds.
// Many shops are part of merged town meshes, so nothing is redrawn: a box (or a disc) is laid over the place and the
// scene's depth says which pixels really are it.  Whatever stands in front (you, a tree, a car) is nearer, so it is
// never tinted.
//   _Mode 0  a building: a gold line round its real outline, light at its foot that spills onto the pavement (the roof is
//            often above the picture; the foot never is), a warm wash and a band of light that climbs it
//   _Mode 1  an outdoor spot: a ring of light on the ground
//   _Mode 2  the low curtain of light standing on that ring (a plain mesh, depth tested)
// Built-in RP, alpha blended, unlit; drawn before the glass, the door badges and the rain.
Shader "Hidden/Sidney/ArrivalGlow"
{
    Properties
    {
        _Color ("Light", Color) = (1, 0.66, 0.12, 1)
        _LineColor ("Line", Color) = (1, 0.78, 0.2, 1)
        _Fade ("Fade", Range(0, 1)) = 1
        _Pulse ("Pulse", Range(0, 1)) = 0
        _Sweep ("Sweep height (m; below zero: none)", Float) = -10
        _Half ("Half width, height, depth", Vector) = (5, 8, 10, 0)
        _Wall ("The front wall, metres behind the front of the box (negative)", Float) = 0
        _You ("Where you stand, in the place's frame", Vector) = (0, 0, 100, 0)
        _Radius ("Disc radius", Float) = 3
        _Mode ("Mode", Float) = 0
        _Cull ("Cull", Float) = 1
        _ZTest ("ZTest", Float) = 8
    }
    SubShader
    {
        Tags { "Queue"="Transparent-50" "RenderType"="Transparent" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" }
        Pass
        {
            Lighting Off ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            Cull [_Cull]
            ZTest [_ZTest]
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            fixed4 _Color, _LineColor;
            float _Fade, _Pulse, _Sweep, _Wall, _Radius, _Mode;
            float4 _Half, _You;
            float4x4 _ToPlace;      // world -> the place: x across, y up from its ground, z out to the street (0 = its front)

            struct v2f { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; float2 uv : TEXCOORD1; };
            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.screen = ComputeScreenPos(o.pos);
                o.uv = v.texcoord.xy;
                return o;
            }

            // where the scene is at this point of the picture, in the place's own frame
            float3 Scene (float2 uv, out float eye)
            {
                eye = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_LOD(_CameraDepthTexture, float4(uv, 0, 0)));
                float2 lens = float2(unity_CameraProjection._11, unity_CameraProjection._22);
                float2 shift = float2(unity_CameraProjection._13, unity_CameraProjection._23);
                float3 view = float3((uv * 2 - 1 + shift) / lens, 1) * eye;
                return mul(_ToPlace, mul(unity_CameraToWorld, float4(view, 1))).xyz;
            }
            static const float Floor = 0.12;
            bool Inside (float3 p)
            {
                return abs(p.x) < _Half.x && p.y > Floor && p.y < _Half.y && p.z < 0.3 && p.z > -_Half.z;
            }
            // well outside it (a wall that lies right on the side of the box is neither: no line all over it)
            bool Outside (float3 p)
            {
                return abs(p.x) > _Half.x + 0.15 || p.y < Floor || p.y > _Half.y + 0.15 || p.z > 0.45 || p.z < -_Half.z - 0.15;
            }
            // you are standing at the door: never lit yourself
            bool Yours (float3 p) { float3 d = p - _You.xyz; return dot(d.xz, d.xz) < 0.36 && d.y > 0.06 && d.y < 2.1; }

            fixed4 Building (float2 uv)
            {
                static const float2 dirs[8] = { float2(1,0), float2(.707,.707), float2(0,1), float2(-.707,.707), float2(-1,0), float2(-.707,-.707), float2(0,-1), float2(.707,-.707) };
                float eye; float3 p = Scene(uv, eye);
                if (Yours(p)) return 0;
                bool here = Inside(p);
                float2 px = (_ScreenParams.y / 1080.0) / _ScreenParams.xy;
                float hard = 0, wide = 0;
                [unroll] for (int i = 0; i < 8; i++)
                {
                    float e1, e2;
                    float3 a = Scene(uv + dirs[i] * px * 2.5, e1), b = Scene(uv + dirs[i] * px * 8, e2);
                    if (here)
                    {
                        // the outline: next to something further off that isn't the place (never next to what stands in front of it)
                        hard += Outside(a) && !Yours(a) && e1 > eye - 0.6 && a.y > 0.3 ? 1 : 0;
                        wide += Outside(b) && !Yours(b) && e2 > eye - 0.6 && b.y > 0.3 ? 1 : 0;
                    }
                    else if (p.y > 0.3 && Outside(p))
                    {
                        hard += Inside(a) && eye > e1 - 0.6 ? 1 : 0;
                        wide += Inside(b) && eye > e2 - 0.6 ? 1 : 0;
                    }
                }
                float edge = saturate(hard * 0.7), glow = saturate(wide / 5);
                float breathe = 0.85 + 0.15 * _Pulse;
                float wash = 0, band = 0;
                if (here)
                {
                    wash = 0.09 * breathe;
                    float d = p.y - _Sweep;
                    band = d > 0 ? exp(-d * d * 6) : exp(-d * d * 0.55);      // a crisp upper edge, a soft tail below
                    band *= 0.6;
                }
                float lineA = max(edge * 0.95, glow * 0.5) * breathe;
                // the foot of the front: a line where the wall meets the ground, and its light on the pavement
                float2 off = float2(max(abs(p.y) - 0.12, 0), p.z - _Wall);
                float foot = length(off), ends = smoothstep(0, 0.5, _Half.x - abs(p.x));
                lineA = max(lineA, max(smoothstep(0.16, 0.06, foot) * 0.95, exp(-foot * 1.5) * 0.6 * step(abs(p.y), 0.6)) * ends * breathe);
                float light = max(wash, band);
                fixed4 c;
                c.rgb = lerp(_Color.rgb, _LineColor.rgb, saturate(lineA + band * 0.6));
                c.a = saturate(light + lineA * (1 - light));
                return c;
            }

            fixed4 Spot (float2 uv)
            {
                float eye; float3 p = Scene(uv, eye);
                float r = length(p.xz);
                // the ground itself, sloping or not, and not what stands on it: only what faces up
                float3 up = normalize(cross(ddy(p), ddx(p)) + float3(0, 1e-7, 0));
                float ground = Yours(p) ? 0 : smoothstep(0.45, 0.7, abs(up.y)) * smoothstep(1.0, 0.7, abs(p.y));
                float ring = smoothstep(0.17, 0.11, abs(r - _Radius + 0.17));
                float glow = r < _Radius ? exp(-(_Radius - r) * 2.2) : 0;
                float ripple = _Sweep > 0 ? smoothstep(0.3, 0.0, abs(r - _Radius * saturate(_Sweep))) * 0.45 * (r < _Radius ? 1 : 0) : 0;
                fixed4 c;
                float a = max(max(ring * 0.95, glow * 0.6), max(ripple, r < _Radius ? 0.18 : 0));
                c.rgb = lerp(_Color.rgb, _LineColor.rgb, ring);
                c.a = a * ground * (0.85 + 0.15 * _Pulse);
                return c;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c;
                if (_Mode > 1.5) c = fixed4(_LineColor.rgb, pow(1 - i.uv.y, 2) * (0.5 + 0.1 * _Pulse));
                else
                {
                    float2 uv = i.screen.xy / i.screen.w;
                    c = _Mode < 0.5 ? Building(uv) : Spot(uv);
                }
                c.a *= _Fade;
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
